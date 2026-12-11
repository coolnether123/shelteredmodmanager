using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace Smm.Shared
{
    internal sealed partial class ModAssemblyMetadata
    {
        private const int CustomAttribute = 12;
        private const byte AttributeType = 0x50, AttributeObject = 0x51, AttributeEnum = 0x55, AttributeArray = 0x1d;

        private int AttributeParentWidth()
        {
            return Coded(5, 6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27, 32, 35, 38, 39, 40, 42, 44, 43);
        }

        private sealed class AttributeArgument
        {
            internal byte Kind;
            internal AttributeArgument Element;
        }

        private string CheckAttributeTypes(ModAssemblyMetadata api, ref int count)
        {
            int parentWidth = AttributeParentWidth();
            int constructorWidth = Coded(3, Method, MemberRef);
            for (uint row = 1; row <= _rows[CustomAttribute]; row++)
            {
                OpenRow(CustomAttribute, row);
                uint parent = ReadIndex(parentWidth);
                uint constructor = ReadIndex(constructorWidth);
                byte[] blob = BlobAt(ReadIndex(_blob));
                // Assembly-qualified names are UTF-8. Attributes that do not name
                // ModAPI cannot contain a serialized ModAPI Type value.
                if (Encoding.UTF8.GetString(blob).IndexOf(ModApi, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                uint signature;
                bool optionalPatchTarget = false;
                switch (constructor & 7)
                {
                    case 2: signature = ReadDefinitionMember(Method, constructor >> 3).Signature; break;
                    case 3:
                        var member = ReadReferenceMember(constructor >> 3);
                        signature = member.Signature;
                        if ((parent & 31) == 0 || (parent & 31) == 3) // MethodDef or TypeDef
                        {
                            var owner = ReferenceOwner(member, null);
                            // PatchRegistry contains Harmony's failure to resolve a target.
                            optionalPatchTarget = owner != null && owner.Name == "HarmonyLib.HarmonyPatch" &&
                                string.Equals(owner.Assembly, "0Harmony", StringComparison.OrdinalIgnoreCase);
                        }
                        break;
                    default: throw InvalidImage();
                }
                using (var sig = new BinaryReader(new MemoryStream(BlobAt(signature))))
                using (var values = new BinaryReader(new MemoryStream(blob)))
                {
                    if (sig.ReadByte() != 0x20 || values.ReadUInt16() != 1)
                        throw InvalidImage();
                    uint fixedCount = ReadCompressed(sig);
                    if (sig.ReadByte() != 0x01)
                        throw InvalidImage();

                    for (uint i = 0; i < fixedCount; i++)
                    {
                        string missing = CheckAttributeValue(api, values, ReadAttributeArgument(api, sig, false, 0),
                            optionalPatchTarget, ref count, 0);
                        if (missing != null)
                            return missing;
                    }

                    int namedCount = values.ReadUInt16();
                    for (int i = 0; i < namedCount; i++)
                    {
                        byte member = values.ReadByte();
                        if (member != 0x53 && member != 0x54)
                            throw InvalidImage();
                        var argument = ReadAttributeArgument(api, values, true, 0);
                        ReadAttributeString(values);
                        string missing = CheckAttributeValue(api, values, argument, optionalPatchTarget, ref count, 0);
                        if (missing != null)
                            return missing;
                    }
                    if (values.BaseStream.Position != values.BaseStream.Length)
                        throw InvalidImage();
                }
            }

            return null;
        }

        private AttributeArgument ReadAttributeArgument(ModAssemblyMetadata api, BinaryReader reader, bool serialized, int depth)
        {
            CheckDepth(depth);
            byte kind = reader.ReadByte();
            var argument = new AttributeArgument { Kind = kind };
            if (kind == AttributeArray)
                argument.Element = ReadAttributeArgument(api, reader, serialized, depth + 1);
            else if (!serialized && kind == 0x1c)
                argument.Kind = AttributeObject;
            else if (!serialized && (kind == 0x11 || kind == 0x12))
            {
                var type = GetTypeIdentity(ReadCompressed(reader), null, 0);
                if (kind == 0x12 && type.Name == "System.Type")
                    argument.Kind = AttributeType;
                else if (kind == 0x11)
                    argument.Kind = ReadEnumStorage(api, type);
                else
                    throw InvalidImage();
            }
            else if (serialized && kind == AttributeEnum)
            {
                string name = ReadAttributeString(reader);
                int comma = name.IndexOf(',');
                argument.Kind = ReadEnumStorage(api, new TypeIdentity
                {
                    Name = comma < 0 ? name : name.Substring(0, comma).TrimEnd(),
                    Assembly = comma < 0 ? _assemblyName : new AssemblyName(name.Substring(comma + 1).Trim()).Name
                });
            }

            return argument;
        }

        private byte ReadEnumStorage(ModAssemblyMetadata api, TypeIdentity type)
        {
            ModAssemblyMetadata owner;
            uint row;
            if (TryFindDefinition(api, type, out owner, out row))
            {
                foreach (var field in owner.Members(row, Field))
                {
                    if (field.Name != "value__")
                        continue;
                    byte[] signature = owner.BlobAt(field.Signature);
                    if (signature.Length == 2 && signature[0] == 0x06 && signature[1] >= 0x04 && signature[1] <= 0x0b)
                        return signature[1];
                    throw InvalidImage();
                }
            }

            // These enum types in the bundled Harmony API have Int32 storage.
            if (string.Equals(type.Assembly, "0Harmony", StringComparison.OrdinalIgnoreCase) &&
                (type.Name == "HarmonyLib.MethodType" || type.Name == "HarmonyLib.ArgumentType" ||
                 type.Name == "HarmonyLib.MethodDispatchType" || type.Name == "HarmonyLib.HarmonyReversePatchType"))
                return 0x08;

            throw new BadImageFormatException("A legacy attribute uses an enum whose storage could not be verified. This mod needs a 2.0 update.");
        }

        private string CheckAttributeValue(ModAssemblyMetadata api, BinaryReader reader, AttributeArgument argument,
            bool optionalPatchTarget, ref int count, int depth)
        {
            CheckDepth(depth);
            switch (argument.Kind)
            {
                case AttributeType:
                    return CheckSerializedType(api, ReadAttributeString(reader), optionalPatchTarget, ref count, 0);
                case AttributeObject:
                    return CheckAttributeValue(api, reader, ReadAttributeArgument(api, reader, true, depth + 1),
                        optionalPatchTarget, ref count, depth + 1);
                case AttributeArray:
                    int length = reader.ReadInt32();
                    if (length < -1 || length > reader.BaseStream.Length - reader.BaseStream.Position)
                        throw InvalidImage();
                    for (int i = 0; i < length; i++)
                    {
                        string missing = CheckAttributeValue(api, reader, argument.Element, optionalPatchTarget, ref count, depth + 1);
                        if (missing != null)
                            return missing;
                    }
                    break;
                case 0x0e:
                    ReadAttributeString(reader);
                    break;
                case 0x02: case 0x04: case 0x05:
                    reader.ReadByte();
                    break;
                case 0x03: case 0x06: case 0x07:
                    reader.ReadUInt16();
                    break;
                case 0x08: case 0x09: case 0x0c:
                    reader.ReadUInt32();
                    break;
                case 0x0a: case 0x0b: case 0x0d:
                    reader.ReadUInt64();
                    break;
                default:
                    throw InvalidImage();
            }
            return null;
        }

        private static string ReadAttributeString(BinaryReader reader)
        {
            if (reader.ReadByte() == 0xff)
                return null;
            reader.BaseStream.Position--;
            uint length = ReadCompressed(reader);
            if (length > reader.BaseStream.Length - reader.BaseStream.Position)
                throw InvalidImage();
            return Encoding.UTF8.GetString(reader.ReadBytes((int)length));
        }

        private static string CheckSerializedType(ModAssemblyMetadata api, string value, bool optionalPatchTarget,
            ref int count, int depth)
        {
            CheckDepth(depth);
            if (string.IsNullOrEmpty(value))
                return null;

            // Split the assembly qualifier at the top level. Generic arguments
            // carry their own bracketed type names and qualifiers.
            int nameEnd = value.Length;
            int rank = 0;
            int suffix = value.Length;
            for (int i = 0; i < value.Length; i++)
            {
                char current = value[i];
                if (current == '\\')
                {
                    i++;
                    continue;
                }
                if (current == '[')
                {
                    suffix = Math.Min(suffix, i);
                    rank++;
                }
                else if (current == ']')
                    rank--;
                else if (rank == 0 && current == ',')
                {
                    nameEnd = i;
                    break;
                }
                else if (rank == 0 && (current == '*' || current == '&'))
                    suffix = Math.Min(suffix, i);
                if (rank < 0)
                    throw InvalidImage();
            }
            if (rank != 0)
                throw InvalidImage();

            string name = value.Substring(0, Math.Min(suffix, nameEnd)).Trim();
            if (nameEnd < value.Length && string.Equals(new AssemblyName(value.Substring(nameEnd + 1).Trim()).Name,
                ModApi, StringComparison.OrdinalIgnoreCase))
            {
                count++;
                uint definition;
                if (!optionalPatchTarget &&
                    (!api._definitions.TryGetValue(name, out definition) || !api.IsAccessibleType(definition, 0)))
                    return name;
            }

            if (name.IndexOf('`') < 0 || suffix >= nameEnd || value[suffix] != '[')
                return null;

            // In a constructed type name, [argument, Assembly] is a single
            // argument. Unqualified arguments are comma separated.
            for (int i = suffix + 1; i < nameEnd && value[i] != ']'; )
            {
                if (value[i] == ',' || char.IsWhiteSpace(value[i]))
                {
                    i++;
                    continue;
                }
                bool qualified = value[i] == '[';
                int start = qualified ? ++i : i;
                rank = 0;
                for (; i < nameEnd; i++)
                {
                    char current = value[i];
                    if (current == '\\')
                        i++;
                    else if (current == '[')
                        rank++;
                    else if (rank == 0 && (current == ']' || (!qualified && current == ',')))
                        break;
                    else if (current == ']')
                        rank--;
                }
                string missing = CheckSerializedType(api, value.Substring(start, i - start), optionalPatchTarget, ref count, depth + 1);
                if (missing != null)
                    return missing;
                if (qualified)
                    i++;
            }
            return null;
        }
    }
}
