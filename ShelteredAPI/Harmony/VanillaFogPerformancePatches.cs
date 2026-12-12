using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml;
using HarmonyLib;
using ModAPI.Core;
using ModAPI.Harmony;
using UnityEngine;

namespace ShelteredAPI.Harmony
{
    [PatchPolicy(PatchDomain.World, "VanillaFogBackupReuse",
        TargetBehavior = "Reuse the fog backup texture between expedition updates.",
        FailureMode = "The game can keep allocating backup textures during expeditions.",
        RollbackStrategy = "Turn off EnableVanillaPerfFixes.",
        StartupTiming = PatchStartupTiming.GameplayDeferred, IsOptional = true)]
    internal static class VanillaFogPerformancePatches
    {
        private static TextureFormat? _backupFormat;

        [HarmonyPatch(typeof(ExpeditionMap), "UpdateBackupFogTexture")]
        internal static class BackupTexture
        {
            private static bool Prefix(ExpeditionMap __instance, ref Texture2D ___backupFogTexture)
            {
                if (!VanillaPerfSettings.EnableVanillaPerfFixes)
                    return true;

                RenderTexture source = __instance.m_fogRenderTexture;
                if (source == null)
                    return true;

                int width = source.width;
                int height = source.height;
                Texture2D previous = ___backupFogTexture;
                Texture2D texture = previous;
                bool replace = previous == null || previous.width != width || previous.height != height ||
                    previous.format != _backupFormat || (Math.Max(width, height) > 1 && previous.mipmapCount <= 1);
                if (replace)
                {
                    // Unity 5.3 and 5.6 choose different formats for this constructor.
                    texture = new Texture2D(width, height);
                    _backupFormat = texture.format;
                }

                try
                {
                    ReadFogPixels(source, texture);
                    texture.Apply();
                }
                catch
                {
                    if (replace)
                        UnityEngine.Object.Destroy(texture);
                    throw;
                }

                if (replace)
                {
                    ___backupFogTexture = texture;
                    if (previous != null)
                        UnityEngine.Object.Destroy(previous);
                }

                return false;
            }
        }

        [HarmonyPatch(typeof(ExpeditionMap), "OnDestroy")]
        internal static class BackupTextureCleanup
        {
            private static void Postfix(Texture2D ___backupFogTexture)
            {
                if (VanillaPerfSettings.EnableVanillaPerfFixes && ___backupFogTexture != null)
                    UnityEngine.Object.Destroy(___backupFogTexture);
            }
        }

        [PatchPolicy(PatchDomain.SaveFlow, "VanillaFogSaveCapture",
            TargetBehavior = "Encode the fog save texture from CPU pixels and release the temporary texture.",
            FailureMode = "Fog capture retains its normal allocation and upload.",
            RollbackStrategy = "Turn off EnableVanillaPerfFixes.",
            StartupTiming = PatchStartupTiming.SaveFlowCritical, IsOptional = true)]
        [HarmonyPatch(typeof(ExpeditionMap), "SaveLoad")]
        internal static class SaveCapture
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                if (!VanillaPerfSettings.EnableVanillaPerfFixes)
                    return instructions;

                bool patched;
                return RewriteFogCapture(instructions, generator, out patched);
            }

            internal static List<CodeInstruction> RewriteFogCapture(
                IEnumerable<CodeInstruction> instructions,
                ILGenerator generator,
                out bool patched)
            {
                patched = false;
                var code = new List<CodeInstruction>(instructions);
                MethodInfo getActive = AccessTools.PropertyGetter(typeof(RenderTexture), "active");
                MethodInfo setActive = AccessTools.PropertySetter(typeof(RenderTexture), "active");
                MethodInfo encode = AccessTools.Method(typeof(Texture2D), "EncodeToPNG", Type.EmptyTypes);
                int start = code.FindIndex(instruction => instruction.Calls(getActive));
                int end = code.FindIndex(instruction => instruction.Calls(encode));
                if (start < 0 || end <= start || end + 1 >= code.Count ||
                    !MatchesFogCapture(code.GetRange(start, end - start + 1), getActive, setActive, encode))
                {
                    MMLog.WarnOnce("VanillaFogSaveCapture", "The fog capture code changed or contains another patch. Using the game's original save path.");
                    return code;
                }

                Label original = generator.DefineLabel();
                Label resume = generator.DefineLabel();
                MethodInfo enabled = AccessTools.PropertyGetter(typeof(VanillaPerfSettings), "EnableVanillaPerfFixes");
                var check = new CodeInstruction(OpCodes.Call, enabled);
                check.labels.AddRange(code[start].labels);
                code[start].labels.Clear();
                code[start].labels.Add(original);
                code[end + 1].labels.Add(resume);

                // Both branches leave the current texture's PNG bytes on the stack.
                // The following backup encode and both XML writes stay in the original code.
                code.InsertRange(start, new[]
                {
                    check,
                    new CodeInstruction(OpCodes.Brfalse, original),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(ExpeditionMap), "m_fogRenderTexture")),
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SaveCapture), "EncodeCurrentFog")),
                    new CodeInstruction(OpCodes.Br, resume)
                });
                patched = true;
                return code;
            }

            private static bool MatchesFogCapture(List<CodeInstruction> capture, MethodInfo getActive, MethodInfo setActive, MethodInfo encode)
            {
                if (capture == null || capture.Count < 6 ||
                    capture.Any(instruction => instruction.blocks.Count != 0) ||
                    capture.Skip(1).Any(instruction => instruction.labels.Count != 0))
                    return false;

                FieldInfo fogRenderTextureField = AccessTools.Field(typeof(ExpeditionMap), "m_fogRenderTexture");
                ConstructorInfo textureConstructor = AccessTools.Constructor(typeof(Texture2D), new[] { typeof(int), typeof(int) });
                ConstructorInfo rectConstructor = AccessTools.Constructor(typeof(Rect), new[] { typeof(float), typeof(float), typeof(float), typeof(float) });
                MethodInfo readPixels = AccessTools.Method(typeof(Texture2D), "ReadPixels", new[] { typeof(Rect), typeof(int), typeof(int) });
                MethodInfo apply = AccessTools.Method(typeof(Texture2D), "Apply", Type.EmptyTypes);

                var observedCalls = new List<MethodBase>();
                for (int i = 0; i < capture.Count; i++)
                {
                    CodeInstruction instruction = capture[i];
                    OpCode op = instruction.opcode;

                    if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj)
                    {
                        var method = instruction.operand as MethodBase;
                        if (method == null)
                            return false;

                        if (IsRenderTextureDimensionGetter(method) || method.Equals(rectConstructor))
                            continue;

                        if (method.Equals(getActive) ||
                            method.Equals(setActive) ||
                            method.Equals(textureConstructor) ||
                            method.Equals(readPixels) ||
                            method.Equals(apply) ||
                            method.Equals(encode))
                        {
                            observedCalls.Add(method);
                            continue;
                        }

                        // Reject any foreign/mod helper call inside the replaced block.
                        return false;
                    }

                    if (op == OpCodes.Ldfld)
                    {
                        if (!Equals(instruction.operand, fogRenderTextureField))
                            return false;
                        continue;
                    }

                    if (IsAllowedFogCaptureOpcode(instruction))
                        continue;

                    // Reject any unrecognized instruction (branches, field writes, Calli, etc.).
                    return false;
                }

                return observedCalls.SequenceEqual(new MethodBase[]
                {
                    getActive,
                    setActive,
                    textureConstructor,
                    readPixels,
                    apply,
                    setActive,
                    encode
                });
            }

            private static bool IsRenderTextureDimensionGetter(MethodBase method)
            {
                if (method == null || (method.Name != "get_width" && method.Name != "get_height"))
                    return false;

                Type declaring = method.DeclaringType;
                return declaring == typeof(RenderTexture) || declaring == typeof(Texture);
            }

            private static bool IsAllowedFogCaptureOpcode(CodeInstruction instruction)
            {
                OpCode op = instruction.opcode;
                if (op == OpCodes.Nop || op == OpCodes.Dup || op == OpCodes.Conv_R4 ||
                    op == OpCodes.Ldarg_0 ||
                    op == OpCodes.Ldloc_0 || op == OpCodes.Ldloc_1 || op == OpCodes.Ldloc_2 || op == OpCodes.Ldloc_3 ||
                    op == OpCodes.Ldloc_S || op == OpCodes.Ldloc ||
                    op == OpCodes.Stloc_0 || op == OpCodes.Stloc_1 || op == OpCodes.Stloc_2 || op == OpCodes.Stloc_3 ||
                    op == OpCodes.Stloc_S || op == OpCodes.Stloc ||
                    op == OpCodes.Ldc_I4_0)
                    return true;

                if ((op == OpCodes.Ldc_I4 || op == OpCodes.Ldc_I4_S) &&
                    instruction.operand != null && Convert.ToInt32(instruction.operand) == 0)
                    return true;

                if (op == OpCodes.Ldc_R4 && instruction.operand is float && (float)instruction.operand == 0f)
                    return true;

                if ((op == OpCodes.Ldarg || op == OpCodes.Ldarg_S) &&
                    instruction.operand != null && Convert.ToInt32(instruction.operand) == 0)
                    return true;

                return false;
            }

            private static byte[] EncodeCurrentFog(RenderTexture source)
            {
                var texture = new Texture2D(source.width, source.height);
                try
                {
                    // ReadPixels fills the CPU copy used by EncodeToPNG.
                    ReadFogPixels(source, texture);
                    return texture.EncodeToPNG();
                }
                finally
                {
                    UnityEngine.Object.Destroy(texture);
                }
            }
        }

        private static void ReadFogPixels(RenderTexture source, Texture2D target)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = source;
                target.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        [PatchPolicy(PatchDomain.SaveFlow, "VanillaSaveByteArrayDecode",
            TargetBehavior = "Decode saved byte arrays without allocating a string for each byte.",
            FailureMode = "The original decoder handles the payload.",
            RollbackStrategy = "Turn off EnableVanillaPerfFixes.",
            StartupTiming = PatchStartupTiming.SaveFlowCritical, IsOptional = true)]
        [HarmonyPatch]
        internal static class SaveByteArray
        {
            private static MethodBase TargetMethod()
            {
                return AccessTools.Method(typeof(SaveData), "SaveLoad", new[] { typeof(string), typeof(byte[]).MakeByRefType() });
            }

            private static bool Prefix(SaveData __instance, string name, XmlNode ___m_current, ref byte[] bytes, ref bool __result)
            {
                if (!VanillaPerfSettings.EnableVanillaPerfFixes || !__instance.isLoading || ___m_current == null ||
                    string.IsNullOrEmpty(name))
                    return true;

                XmlElement element;
                try
                {
                    element = ___m_current.SelectSingleNode(name) as XmlElement;
                }
                catch (System.Xml.XPath.XPathException)
                {
                    return true;
                }

                byte[] decoded;
                if (element == null || !TryDecodeHyphenHex(element.InnerText, out decoded))
                    return true;

                bytes = decoded;
                __result = true;
                return false;
            }
        }

        internal static bool TryDecodeHyphenHex(string text, out byte[] result)
        {
            result = null;
            // BitConverter writes two digits per byte. Let vanilla handle every other shape.
            if (string.IsNullOrEmpty(text) || text.Length % 3 != 2)
                return false;

            var bytes = new byte[text.Length / 3 + 1];
            for (int i = 0, offset = 0; i < bytes.Length; i++, offset += 3)
            {
                int high = HexDigit(text[offset]);
                int low = HexDigit(text[offset + 1]);
                if (high < 0 || low < 0 || (i > 0 && text[offset - 1] != '-'))
                    return false;

                bytes[i] = (byte)((high << 4) | low);
            }

            result = bytes;
            return true;
        }

        private static int HexDigit(char digit)
        {
            if (digit >= '0' && digit <= '9')
                return digit - '0';

            int lower = digit | 0x20;
            return lower >= 'a' && lower <= 'f' ? lower - 'a' + 10 : -1;
        }
    }
}
