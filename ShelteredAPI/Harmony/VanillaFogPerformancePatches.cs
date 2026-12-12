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

                var code = new List<CodeInstruction>(instructions);
                MethodInfo getActive = AccessTools.PropertyGetter(typeof(RenderTexture), "active");
                MethodInfo setActive = AccessTools.PropertySetter(typeof(RenderTexture), "active");
                MethodInfo encode = AccessTools.Method(typeof(Texture2D), "EncodeToPNG", Type.EmptyTypes);
                int start = code.FindIndex(instruction => instruction.Calls(getActive));
                int end = code.FindIndex(instruction => instruction.Calls(encode));
                if (start < 0 || end <= start || end + 1 >= code.Count ||
                    !MatchesFogCapture(code.GetRange(start, end - start + 1), setActive, encode))
                {
                    MMLog.WarnOnce("VanillaFogSaveCapture", "The fog capture code changed. Using the game's original save path.");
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
                return code;
            }

            private static bool MatchesFogCapture(List<CodeInstruction> capture, MethodInfo setActive, MethodInfo encode)
            {
                if (capture.Any(instruction => instruction.blocks.Count != 0) ||
                    capture.Skip(1).Any(instruction => instruction.labels.Count != 0))
                    return false;

                var textureConstructor = AccessTools.Constructor(typeof(Texture2D), new[] { typeof(int), typeof(int) });
                var readPixels = AccessTools.Method(typeof(Texture2D), "ReadPixels", new[] { typeof(Rect), typeof(int), typeof(int) });
                var apply = AccessTools.Method(typeof(Texture2D), "Apply", Type.EmptyTypes);
                var operations = capture.Select(instruction => instruction.operand as MethodBase).Where(method =>
                    method != null && (method.Equals(setActive) || method.DeclaringType == typeof(Texture2D)));
                return operations.SequenceEqual(new MethodBase[] { setActive, textureConstructor, readPixels, apply, setActive, encode });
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
