using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace Smm.Shared
{
    internal sealed partial class ModAssemblyMetadata
    {
        private const string ModApi = "ModAPI";
        private const int InstanceField = 1, StaticField = 2;

        private string CheckAgainst(ModAssemblyMetadata api, out int count)
        {
            count = 0;
            for (uint row = 1; row <= _rows[TypeRef]; row++)
            {
                var type = GetTypeIdentity((row << 2) | 1, null, 0);
                if (!IsModApi(type))
                    continue;
                count++;
                uint definition;
                if (!api._definitions.TryGetValue(type.Name, out definition) || !api.IsAccessibleType(definition, 0))
                    return type.Name;
            }

            Dictionary<uint, int> fieldUses = null;
            for (uint row = 1; row <= _rows[MemberRef]; row++)
            {
                var member = ReadReferenceMember(row);
                var owner = ReferenceOwner(member, null);
                if (!IsModApi(owner))
                    continue;

                count++;
                string signature = Signature(member.Signature, owner.Arguments);
                int table = signature.StartsWith("field ", StringComparison.Ordinal) ? Field : Method;
                int fieldUse = 0;
                if (table == Field)
                {
                    if (fieldUses == null)
                        fieldUses = ReadFieldUses();
                    fieldUses.TryGetValue(row, out fieldUse);
                }
                uint definition;
                if (!api._definitions.TryGetValue(owner.Name, out definition) ||
                    !api.HasMember(api, definition, owner.Arguments, member.Name, signature, table, fieldUse, 0))
                    return owner.Name + "::" + member.Name + " " + signature;
            }

            for (uint row = 1; row <= _rows[TypeDef]; row++)
            {
                bool concrete = (ReadDefinition(row).Attributes & TypeAttributes.Abstract) == 0;
                string missing = CheckInheritedInterfaces(api, this, row, null, concrete ? row : 0, ref count, 0);
                if (missing != null)
                    return missing;
            }

            return CheckAttributeTypes(api, ref count);
        }

        private static bool IsModApi(TypeIdentity type)
        {
            return type != null && string.Equals(type.Assembly, ModApi, StringComparison.OrdinalIgnoreCase);
        }

        private bool IsAccessibleType(uint row, int depth)
        {
            CheckDepth(depth);
            var access = ReadDefinition(row).Attributes & TypeAttributes.VisibilityMask;
            uint parent;
            if (!_nested.TryGetValue(row, out parent))
                return access == TypeAttributes.Public;
            return (access == TypeAttributes.NestedPublic || access == TypeAttributes.NestedFamily ||
                access == TypeAttributes.NestedFamORAssem) && IsAccessibleType(parent, depth + 1);
        }

        private bool HasMember(ModAssemblyMetadata api, uint row, string[] arguments, string name, string signature,
            int table, int fieldUse, int depth)
        {
            CheckDepth(depth);
            foreach (var member in Members(row, table))
            {
                // Field and method accessibility and static flags share these bit values.
                var access = (MethodAttributes)member.Attributes & MethodAttributes.MemberAccessMask;
                if (member.Name != name || (access != MethodAttributes.Public &&
                    access != MethodAttributes.Family && access != MethodAttributes.FamORAssem))
                    continue;
                int shape = (member.Attributes & (ushort)MethodAttributes.Static) != 0 ? StaticField : InstanceField;
                if ((fieldUse == 0 || fieldUse == shape) && Signature(member.Signature, arguments) == signature)
                    return true;
            }

            if (name == ".ctor" || name == ".cctor")
                return false;
            uint baseType = ReadDefinition(row).Base;
            uint definition;
            ModAssemblyMetadata metadata;
            if (baseType != 0)
            {
                var parent = GetTypeIdentity(baseType, arguments, 0);
                if (TryFindDefinition(api, parent, out metadata, out definition) &&
                    metadata.HasMember(api, definition, parent.Arguments, name, signature, table, fieldUse, depth + 1))
                    return true;
            }
            List<uint> interfaces;
            if ((ReadDefinition(row).Attributes & TypeAttributes.Interface) != 0 && _interfaces.TryGetValue(row, out interfaces))
            {
                foreach (uint contract in interfaces)
                {
                    var parent = GetTypeIdentity(contract, arguments, 0);
                    if (TryFindDefinition(api, parent, out metadata, out definition) &&
                        metadata.HasMember(api, definition, parent.Arguments, name, signature, table, fieldUse, depth + 1))
                        return true;
                }
            }
            return false;
        }

        private bool TryFindDefinition(ModAssemblyMetadata api, TypeIdentity type, out ModAssemblyMetadata metadata, out uint row)
        {
            metadata = type.Assembly == _assemblyName ? this : IsModApi(type) ? api : null;
            row = 0;
            return metadata != null && metadata._definitions.TryGetValue(type.Name, out row);
        }

        private string CheckInheritedInterfaces(ModAssemblyMetadata api, ModAssemblyMetadata declaring, uint row,
            string[] arguments, uint implementation, ref int count, int depth)
        {
            CheckDepth(depth);
            List<uint> contracts;
            if (declaring._interfaces.TryGetValue(row, out contracts))
            {
                foreach (uint contract in contracts)
                {
                    var type = declaring.GetTypeIdentity(contract, arguments, 0);
                    uint definition;
                    ModAssemblyMetadata owner;
                    if (IsModApi(type))
                    {
                        count++;
                        string missing = CheckInterface(api, type, implementation, depth + 1);
                        if (missing != null)
                            return missing;
                    }
                    else if (declaring.TryFindDefinition(api, type, out owner, out definition))
                    {
                        string missing = CheckInheritedInterfaces(api, owner, definition, type.Arguments, implementation, ref count, depth + 1);
                        if (missing != null)
                            return missing;
                    }
                }
            }

            uint baseType = declaring.ReadDefinition(row).Base;
            if (baseType != 0)
            {
                var parent = declaring.GetTypeIdentity(baseType, arguments, 0);
                uint definition;
                ModAssemblyMetadata owner;
                if (declaring.TryFindDefinition(api, parent, out owner, out definition))
                    return CheckInheritedInterfaces(api, owner, definition, parent.Arguments, implementation, ref count, depth + 1);
            }
            return null;
        }

        private string CheckInterface(ModAssemblyMetadata api, TypeIdentity contract, uint implementation, int depth)
        {
            CheckDepth(depth);
            uint row;
            if (!api._definitions.TryGetValue(contract.Name, out row) ||
                (api.ReadDefinition(row).Attributes & TypeAttributes.Interface) == 0)
                return contract.Name + " (interface)";
            if (implementation == 0)
                return null;
            foreach (var method in api.Members(row, Method))
            {
                if ((method.Attributes & (ushort)MethodAttributes.Abstract) == 0)
                    continue;
                string signature = api.Signature(method.Signature, contract.Arguments);
                if (!ImplementsMethod(api, this, implementation, null, contract, method.Name, signature, depth + 1))
                    return contract.Name + "::" + method.Name + " " + signature + " (interface implementation)";
            }
            List<uint> parents;
            if (api._interfaces.TryGetValue(row, out parents))
            {
                foreach (uint parent in parents)
                {
                    var type = api.GetTypeIdentity(parent, contract.Arguments, 0);
                    if (!IsModApi(type))
                        continue; // Only ModAPI's contract can change in this gate.
                    string missing = CheckInterface(api, type, implementation, depth + 1);
                    if (missing != null)
                        return missing;
                }
            }
            return null;
        }

        private bool ImplementsMethod(ModAssemblyMetadata api, ModAssemblyMetadata declaring, uint row, string[] arguments,
            TypeIdentity contract, string name, string signature, int depth)
        {
            CheckDepth(depth);
            foreach (var method in declaring.Members(row, Method))
            {
                var flags = (MethodAttributes)method.Attributes;
                if (method.Name == name && (flags & (MethodAttributes.MemberAccessMask | MethodAttributes.Abstract)) ==
                    MethodAttributes.Public && (flags & MethodAttributes.Virtual) != 0 &&
                    declaring.Signature(method.Signature, arguments) == signature)
                    return true;
            }

            List<uint> overrides;
            if (declaring._overrides.TryGetValue(row, out overrides))
            {
                foreach (uint entry in overrides)
                {
                    declaring.OpenRow(MethodImpl, entry);
                    declaring.ReadIndex(declaring.Index(TypeDef));
                    int width = declaring.Coded(1, Method, MemberRef);
                    uint body = declaring.ReadIndex(width), declaration = declaring.ReadIndex(width);
                    if ((declaration & 1) == 0 || (body & 1) != 0)
                        continue;
                    var member = declaring.ReadReferenceMember(declaration >> 1);
                    var owner = declaring.ReferenceOwner(member, arguments);
                    if (owner == null || owner.Signature != contract.Signature || member.Name != name ||
                        declaring.Signature(member.Signature, owner.Arguments) != signature)
                        continue;
                    var method = declaring.ReadDefinitionMember(Method, body >> 1);
                    if ((method.Attributes & (ushort)MethodAttributes.Abstract) == 0 &&
                        declaring.Signature(method.Signature, arguments) == signature)
                        return true;
                }
            }

            uint baseType = declaring.ReadDefinition(row).Base;
            if (baseType == 0)
                return false;
            var parent = declaring.GetTypeIdentity(baseType, arguments, 0);
            ModAssemblyMetadata ownerMetadata;
            uint definition;
            return declaring.TryFindDefinition(api, parent, out ownerMetadata, out definition) &&
                ImplementsMethod(api, ownerMetadata, definition, parent.Arguments, contract, name, signature, depth + 1);
        }

        private static class IlOpcodes
        {
            internal static readonly Dictionary<ushort, OperandType> Operands = Create();

            private static Dictionary<ushort, OperandType> Create()
            {
                var operands = new Dictionary<ushort, OperandType>();
                foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (field.FieldType != typeof(OpCode))
                        continue;
                    var opcode = (OpCode)field.GetValue(null);
                    operands[(ushort)opcode.Value] = opcode.OperandType;
                }
                return operands;
            }
        }

        private Dictionary<uint, int> ReadFieldUses()
        {
            // Field signatures carry the type only. The IL instruction determines
            // whether the caller expects static or instance storage.
            var uses = new Dictionary<uint, int>();
            for (uint row = 1; row <= _rows[Method]; row++)
            {
                OpenRow(Method, row);
                uint rva = _reader.ReadUInt32();
                if (rva == 0 || (_reader.ReadUInt16() & 3) != 0)
                    continue;
                MapRva(_sections, _sectionCount, rva, 1);
                byte header = _reader.ReadByte();
                uint offset, size;
                if ((header & 3) == 2)
                {
                    offset = 1;
                    size = (uint)(header >> 2);
                }
                else if ((header & 3) == 3)
                {
                    MapRva(_sections, _sectionCount, rva, 12);
                    offset = (uint)(_reader.ReadUInt16() >> 12) * 4;
                    _reader.ReadUInt16();
                    size = _reader.ReadUInt32();
                    if (offset < 12)
                        throw InvalidImage();
                }
                else
                    throw InvalidImage();
                long start = MapRva(_sections, _sectionCount, checked(rva + offset), size);
                long end = start + size;
                while (_reader.BaseStream.Position < end)
                {
                    ushort opcode = _reader.ReadByte();
                    if (opcode == 0xfe)
                    {
                        Seek(_reader.BaseStream.Position, 1, end);
                        opcode = (ushort)(0xfe00 | _reader.ReadByte());
                    }
                    OperandType operand;
                    if (!IlOpcodes.Operands.TryGetValue(opcode, out operand))
                        throw InvalidImage();
                    switch (operand)
                    {
                        case OperandType.InlineField:
                            Seek(_reader.BaseStream.Position, 4, end);
                            uint token = _reader.ReadUInt32();
                            if ((token >> 24) == MemberRef)
                            {
                                uint reference = token & 0xffffff;
                                int previous;
                                uses.TryGetValue(reference, out previous);
                                int shape = opcode == 0x7e || opcode == 0x7f || opcode == 0x80 ? StaticField : InstanceField;
                                uses[reference] = previous | shape;
                            }
                            break;
                        case OperandType.InlineNone: break;
                        case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar:
                            SkipOperand(1, end); break;
                        case OperandType.InlineVar: SkipOperand(2, end); break;
                        case OperandType.InlineI8: case OperandType.InlineR: SkipOperand(8, end); break;
                        case OperandType.InlineSwitch:
                            Seek(_reader.BaseStream.Position, 4, end);
                            SkipOperand(4L * _reader.ReadUInt32(), end);
                            break;
                        case OperandType.InlineBrTarget: case OperandType.InlineI: case OperandType.InlineMethod:
                        case OperandType.InlineSig: case OperandType.InlineString: case OperandType.InlineTok:
                        case OperandType.InlineType: case OperandType.ShortInlineR:
                            SkipOperand(4, end); break;
                        default: throw InvalidImage();
                    }
                }
            }
            return uses;
        }

        private void SkipOperand(long size, long end)
        {
            Seek(_reader.BaseStream.Position + size, 0, end);
        }
    }
}
