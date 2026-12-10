using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace Smm.Shared
{
    internal sealed partial class ModAssemblyMetadata
    {
        private const int TypeRef = 1, TypeDef = 2, Field = 4, Method = 6,
            InterfaceImpl = 9, MemberRef = 10, MethodImpl = 25, TypeSpec = 27;

        private List<AssemblyName> _references;
        private string _assemblyName;
        private readonly Dictionary<uint, TypeIdentity> _types = new Dictionary<uint, TypeIdentity>();
        private readonly Dictionary<uint, uint> _nested = new Dictionary<uint, uint>();
        private readonly Dictionary<string, uint> _definitions = new Dictionary<string, uint>(StringComparer.Ordinal);
        private readonly Dictionary<uint, List<uint>> _interfaces = new Dictionary<uint, List<uint>>();
        private readonly Dictionary<uint, List<uint>> _overrides = new Dictionary<uint, List<uint>>();

        private sealed class TypeIdentity
        {
            public string Name;
            public string Assembly;
            public uint Definition;
            public string[] Arguments;
            public string Signature
            {
                get
                {
                    var name = "[" + Assembly + "]" + Name;
                    return Arguments == null ? name : name + "<" + string.Join(",", Arguments) + ">";
                }
            }
        }

        private struct TypeDefinition
        {
            public TypeAttributes Attributes;
            public uint Base, Fields, Methods;
        }

        private struct Member
        {
            public uint Parent, Signature;
            public string Name;
            public ushort Attributes;
        }

        private void IndexDefinitions(List<AssemblyName> references)
        {
            _references = references;
            OpenRow(32, 1);
            _reader.BaseStream.Position += 16 + _blob;
            _assemblyName = StringAt(ReadIndex(_strings));
            // Portable modules in a multifile assembly have independent reference tables.
            for (uint row = 1; row <= _rows[38]; row++)
            {
                OpenRow(38, row);
                if ((_reader.ReadUInt32() & 1) == 0)
                    throw new BadImageFormatException("Multifile assemblies cannot be checked.");
            }

            for (uint row = 1; row <= _rows[41]; row++)
            {
                OpenRow(41, row);
                uint child = ReadIndex(Index(TypeDef));
                _nested.Add(child, ReadIndex(Index(TypeDef)));
            }
            for (uint row = 1; row <= _rows[TypeDef]; row++)
                _definitions.Add(GetTypeIdentity(row << 2, null, 0).Name, row);
            for (uint row = 1; row <= _rows[InterfaceImpl]; row++)
            {
                OpenRow(InterfaceImpl, row);
                uint type = ReadIndex(Index(TypeDef));
                AddToIndex(_interfaces, type, ReadIndex(Coded(2, TypeDef, TypeRef, TypeSpec)));
            }
            for (uint row = 1; row <= _rows[MethodImpl]; row++)
            {
                OpenRow(MethodImpl, row);
                uint type = ReadIndex(Index(TypeDef));
                AddToIndex(_overrides, type, row);
            }
        }

        private static void AddToIndex(Dictionary<uint, List<uint>> index, uint type, uint item)
        {
            List<uint> items;
            if (!index.TryGetValue(type, out items))
                index.Add(type, items = new List<uint>());
            items.Add(item);
        }

        private TypeIdentity GetTypeIdentity(uint coded, string[] arguments, int depth)
        {
            CheckDepth(depth);
            uint row = coded >> 2;
            uint kind = coded & 3;
            TypeIdentity value;
            if (kind != 2 && _types.TryGetValue(coded, out value))
                return value;
            if (kind == 2)
            {
                OpenRow(TypeSpec, row);
                using (var signature = new BinaryReader(new MemoryStream(BlobAt(ReadIndex(_blob)))))
                {
                    byte element = signature.ReadByte();
                    if (element == 0x1d || element == 0x14 || element == 0x0f || element == 0x10 ||
                        element == 0x13 || element == 0x1e || element == 0x1b)
                    {
                        // An array or pointer has no ModAPI declaring type. Its
                        // element TypeRefs are checked separately.
                        return new TypeIdentity { Name = ReadType(signature, arguments, depth + 1, element), Assembly = "" };
                    }
                    if (element != 0x15)
                        throw InvalidImage();
                    value = ReadGenericType(signature, arguments, depth + 1);
                    if (signature.BaseStream.Position != signature.BaseStream.Length)
                        throw InvalidImage();
                    return value;
                }
            }

            uint scope;
            string name, ns;
            if (kind == 0)
            {
                OpenRow(TypeDef, row);
                _reader.ReadUInt32();
                uint nameIndex = ReadIndex(_strings), nsIndex = ReadIndex(_strings);
                name = StringAt(nameIndex);
                ns = StringAt(nsIndex);
                _nested.TryGetValue(row, out scope);
                value = new TypeIdentity { Name = Qualify(ns, name), Assembly = _assemblyName, Definition = row };
                if (scope != 0)
                    value.Name = GetTypeIdentity(scope << 2, null, depth + 1).Name + "+" + name;
            }
            else if (kind == 1)
            {
                OpenRow(TypeRef, row);
                scope = ReadIndex(Coded(2, 0, 26, 35, TypeRef));
                uint nameIndex = ReadIndex(_strings), nsIndex = ReadIndex(_strings);
                name = StringAt(nameIndex);
                ns = StringAt(nsIndex);
                value = new TypeIdentity { Name = Qualify(ns, name), Assembly = _assemblyName };
                if ((scope & 3) == 2)
                    value.Assembly = _references[checked((int)(scope >> 2) - 1)].Name;
                else if ((scope & 3) == 3)
                {
                    var parent = GetTypeIdentity(((scope >> 2) << 2) | 1, null, depth + 1);
                    value.Name = parent.Name + "+" + name;
                    value.Assembly = parent.Assembly;
                }
            }
            else
                throw InvalidImage();
            _types.Add(coded, value);
            return value;
        }

        private static string Qualify(string ns, string name)
        {
            return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
        }

        private TypeDefinition ReadDefinition(uint row)
        {
            OpenRow(TypeDef, row);
            var type = new TypeDefinition();
            type.Attributes = (TypeAttributes)_reader.ReadUInt32();
            _reader.BaseStream.Position += 2 * _strings;
            type.Base = ReadIndex(Coded(2, TypeDef, TypeRef, TypeSpec));
            type.Fields = ReadIndex(Index(ListTable(Field)));
            type.Methods = ReadIndex(Index(ListTable(Method)));
            return type;
        }

        private int ListTable(int table)
        {
            return _rows[table - 1] != 0 ? table - 1 : table;
        }

        private Member ReadDefinitionMember(int table, uint row)
        {
            OpenRow(table, row);
            if (table == Method)
                _reader.BaseStream.Position += 6;
            ushort attributes = _reader.ReadUInt16();
            uint name = ReadIndex(_strings), signature = ReadIndex(_blob);
            return new Member { Name = StringAt(name), Signature = signature, Attributes = attributes };
        }

        private IEnumerable<Member> Members(uint typeRow, int table)
        {
            var owner = ReadDefinition(typeRow);
            var next = typeRow < _rows[TypeDef] ? ReadDefinition(typeRow + 1) : new TypeDefinition
            {
                Fields = _rows[ListTable(Field)] + 1,
                Methods = _rows[ListTable(Method)] + 1
            };
            uint start = table == Field ? owner.Fields : owner.Methods;
            uint end = table == Field ? next.Fields : next.Methods;
            if (start == 0 || end < start || end > _rows[ListTable(table)] + 1)
                throw InvalidImage();
            for (uint row = start; row < end; row++)
            {
                uint actual = row;
                if (ListTable(table) != table)
                {
                    OpenRow(table - 1, row);
                    actual = ReadIndex(Index(table));
                }
                yield return ReadDefinitionMember(table, actual);
            }
        }

        private Member ReadReferenceMember(uint row)
        {
            OpenRow(MemberRef, row);
            uint parent = ReadIndex(Coded(3, TypeDef, TypeRef, 26, Method, TypeSpec));
            uint name = ReadIndex(_strings), signature = ReadIndex(_blob);
            return new Member { Parent = parent, Name = StringAt(name), Signature = signature };
        }

        private TypeIdentity ReferenceOwner(Member member, string[] arguments)
        {
            uint row = member.Parent >> 3;
            switch (member.Parent & 7)
            {
                case 0: return GetTypeIdentity(row << 2, arguments, 0);
                case 1: return GetTypeIdentity((row << 2) | 1, arguments, 0);
                case 4: return GetTypeIdentity((row << 2) | 2, arguments, 0);
                default: return null; // Local vararg definition or global member in another module.
            }
        }

        private static void CheckDepth(int depth)
        {
            // limit-justified: untrusted metadata can encode recursive TypeSpecs and cyclic type hierarchies.
            if (depth >= 128)
                throw new BadImageFormatException("Metadata nesting exceeds 128 levels.");
        }

        private static uint ReadCompressed(BinaryReader reader)
        {
            return ReadCompressed(reader, out _);
        }

        private TypeIdentity ReadGenericType(BinaryReader reader, string[] arguments, int depth)
        {
            byte kind = reader.ReadByte();
            if (kind != 0x11 && kind != 0x12)
                throw InvalidImage();
            var type = GetTypeIdentity(ReadCompressed(reader), arguments, depth + 1);
            uint count = ReadCompressed(reader);
            if (count > reader.BaseStream.Length - reader.BaseStream.Position)
                throw InvalidImage();
            var closedArguments = new string[count];
            for (int i = 0; i < closedArguments.Length; i++)
                closedArguments[i] = ReadType(reader, arguments, depth + 1);
            return new TypeIdentity
            {
                Name = type.Name, Assembly = type.Assembly, Definition = type.Definition, Arguments = closedArguments
            };
        }

        private static readonly string[] PrimitiveTypes =
        {
            null, "void", "bool", "char", "int8", "uint8", "int16", "uint16", "int32", "uint32",
            "int64", "uint64", "float32", "float64", "string"
        };

        private string ReadType(BinaryReader reader, string[] arguments, int depth, int element = -1)
        {
            CheckDepth(depth);
            if (element == -1)
                element = reader.ReadByte();
            if (element > 0 && element < PrimitiveTypes.Length)
                return PrimitiveTypes[element];
            switch (element)
            {
                case 0x0f: return ReadType(reader, arguments, depth + 1) + "*";
                case 0x10: return ReadType(reader, arguments, depth + 1) + "&";
                case 0x11: case 0x12:
                    return (element == 0x11 ? "valuetype " : "class ") +
                        GetTypeIdentity(ReadCompressed(reader), arguments, depth + 1).Signature;
                case 0x13:
                    uint index = ReadCompressed(reader);
                    return arguments != null && index < arguments.Length ? arguments[index] : "!" + index;
                case 0x14:
                    string item = ReadType(reader, arguments, depth + 1);
                    uint rank = ReadCompressed(reader), sizes = ReadCompressed(reader);
                    var shape = new System.Text.StringBuilder(item).Append("[").Append(rank).Append(":");
                    for (uint i = 0; i < sizes; i++)
                        shape.Append(ReadCompressed(reader)).Append(",");
                    uint bounds = ReadCompressed(reader);
                    shape.Append(":");
                    for (uint i = 0; i < bounds; i++)
                    {
                        int bits;
                        uint encoded = ReadCompressed(reader, out bits);
                        int lower = (int)(encoded >> 1);
                        if ((encoded & 1) != 0)
                            lower -= 1 << (bits - 1);
                        shape.Append(lower).Append(",");
                    }
                    return shape.Append("]").ToString();
                case 0x15: return ReadGenericType(reader, arguments, depth + 1).Signature;
                case 0x16: return "typedref";
                case 0x18: return "native int";
                case 0x19: return "native uint";
                case 0x1b: return "fnptr " + ReadSignature(reader, arguments, depth + 1);
                case 0x1c: return "object";
                case 0x1d: return ReadType(reader, arguments, depth + 1) + "[]";
                case 0x1e: return "!!" + ReadCompressed(reader);
                case 0x1f: case 0x20:
                    string modifier = GetTypeIdentity(ReadCompressed(reader), arguments, depth + 1).Signature;
                    return (element == 0x1f ? "modreq(" : "modopt(") + modifier + ") " +
                        ReadType(reader, arguments, depth + 1);
                case 0x41: return "...," + ReadType(reader, arguments, depth + 1);
                default: throw InvalidImage();
            }
        }

        private string Signature(uint blob, string[] arguments)
        {
            using (var reader = new BinaryReader(new MemoryStream(BlobAt(blob))))
            {
                string signature = ReadSignature(reader, arguments, 0);
                if (reader.BaseStream.Position != reader.BaseStream.Length)
                    throw InvalidImage();
                return signature;
            }
        }

        private string ReadSignature(BinaryReader reader, string[] arguments, int depth)
        {
            byte callingConvention = reader.ReadByte();
            if (callingConvention == 6)
                return "field " + ReadType(reader, arguments, depth + 1);
            uint arity = (callingConvention & 0x10) != 0 ? ReadCompressed(reader) : 0;
            uint count = ReadCompressed(reader);
            if (count >= reader.BaseStream.Length - reader.BaseStream.Position)
                throw InvalidImage();
            string result = ReadType(reader, arguments, depth + 1);
            var parameters = new string[count];
            for (int i = 0; i < parameters.Length; i++)
                parameters[i] = ReadType(reader, arguments, depth + 1);
            return ((callingConvention & 0x20) != 0 ? "instance " : "static ") +
                result + " (" + string.Join(", ", parameters) + ") [call " + callingConvention + ", arity " + arity + "]";
        }
    }
}
