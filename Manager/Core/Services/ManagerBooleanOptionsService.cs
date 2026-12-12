using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using ModAPI.Core;
using ShelteredModManager.Shared.ScenarioEditor;

namespace Manager.Core.Services
{
    /// <summary>Desktop serialization and path adapter for runtime-owned boolean options.</summary>
    internal sealed class ManagerBooleanOptionsService
    {
        private const string OptionsFileName = "manager_options.json";
        private const string DisableUnityLogSuppressionOptionId = "ModAPI.DisableUnityLogSuppression";
        private readonly string _optionsPath;
        private static readonly ManagerBooleanOptionDescriptor[] BuiltInOptions =
        {
            new ManagerBooleanOptionDescriptor
            {
                Id = ScenarioEditorBooleanOptionDescriptor.Id,
                Owner = ScenarioEditorBooleanOptionDescriptor.Owner,
                Label = ScenarioEditorBooleanOptionDescriptor.Label,
                Description = ScenarioEditorBooleanOptionDescriptor.Description,
                DefaultValue = ScenarioEditorBooleanOptionDescriptor.DefaultValue,
                RequiresRestart = ScenarioEditorBooleanOptionDescriptor.RequiresRestart,
                SortOrder = ScenarioEditorBooleanOptionDescriptor.SortOrder
            },
            new ManagerBooleanOptionDescriptor
            {
                Id = DisableUnityLogSuppressionOptionId,
                Owner = "ModAPI",
                Label = "Disable Unity Log Suppression",
                Description = "Mirrors all Unity warnings/logs into SMM logs. Errors, asserts, and exceptions are always mirrored regardless of this option.",
                DefaultValue = false,
                RequiresRestart = true,
                SortOrder = 20
            }
        };

        internal ManagerBooleanOptionsService()
        {
            _optionsPath = Path.Combine(ResolveBinDirectory(), OptionsFileName);
        }

        internal IList<ManagerBooleanOptionRecord> Load()
        {
            ManagerBooleanOptionsFile file = LoadFile();
            if (EnsureBuiltInOptions(file)) SaveFile(file);
            List<ManagerBooleanOptionRecord> options = new List<ManagerBooleanOptionRecord>();
            if (file.booleans != null) options.AddRange(file.booleans);
            options.Sort(CompareOptions);
            return options;
        }

        internal void SetBool(string id, bool value)
        {
            if (string.IsNullOrEmpty(id)) return;
            ManagerBooleanOptionsFile file = LoadFile();
            EnsureBuiltInOptions(file);
            if (ManagerBooleanOptionPolicy.TrySetValue(file, id, value)) SaveFile(file);
        }

        private static bool EnsureBuiltInOptions(ManagerBooleanOptionsFile file)
        {
            if (file == null) return false;
            bool changed = false;
            for (int i = 0; i < BuiltInOptions.Length; i++)
                changed |= ManagerBooleanOptionPolicy.MergeDefinition(file, BuiltInOptions[i]);
            return changed;
        }

        private ManagerBooleanOptionsFile LoadFile()
        {
            try
            {
                if (File.Exists(_optionsPath))
                {
                    string json = File.ReadAllText(_optionsPath);
                    ManagerBooleanOptionsFile file = ParseOptionsFile(json);
                    if (file != null)
                    {
                        ManagerBooleanOptionPolicy.Normalize(file);
                        return file;
                    }
                    throw new InvalidDataException("The options file is empty or invalid.");
                }
            }
            catch (Exception ex)
            {
                throw new IOException("Runtime manager options could not be read. The saved options were preserved.", ex);
            }
            return new ManagerBooleanOptionsFile();
        }

        private void SaveFile(ManagerBooleanOptionsFile file)
        {
            try
            {
                if (file == null) file = new ManagerBooleanOptionsFile();
                ManagerBooleanOptionPolicy.Normalize(file);
                string dir = Path.GetDirectoryName(_optionsPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string json = SerializeOptionsFile(file);
                AtomicFile.WriteAllText(_optionsPath, json);
            }
            catch (Exception ex)
            {
                throw new IOException("Runtime manager options could not be saved.", ex);
            }
        }

        private static ManagerBooleanOptionsFile ParseOptionsFile(string json)
        {
            Dictionary<string, object> root = SimpleJsonParser.ParseObject(json);
            var file = new ManagerBooleanOptionsFile();
            object verObj;
            if (root.TryGetValue("version", out verObj) && verObj != null)
                file.version = SimpleJsonParser.GetInt32(root, "version");

            object booleansObj;
            if (root.TryGetValue("booleans", out booleansObj) && booleansObj != null)
            {
                var list = booleansObj as List<object>;
                if (list == null)
                    throw new InvalidDataException("Expected 'booleans' to be a JSON array.");
                var records = new List<ManagerBooleanOptionRecord>(list.Count);
                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i] as Dictionary<string, object>;
                    if (item == null)
                        continue;
                    records.Add(new ManagerBooleanOptionRecord
                    {
                        id = SimpleJsonParser.GetString(item, "id"),
                        owner = SimpleJsonParser.GetString(item, "owner"),
                        label = SimpleJsonParser.GetString(item, "label"),
                        description = SimpleJsonParser.GetString(item, "description"),
                        value = SimpleJsonParser.GetBool(item, "value"),
                        defaultValue = SimpleJsonParser.GetBool(item, "defaultValue"),
                        requiresRestart = SimpleJsonParser.GetBool(item, "requiresRestart"),
                        sortOrder = SimpleJsonParser.GetInt32(item, "sortOrder")
                    });
                }
                file.booleans = records.ToArray();
            }
            return file;
        }

        private static string SerializeOptionsFile(ManagerBooleanOptionsFile file)
        {
            var sb = new StringBuilder(512);
            sb.Append("{\"version\":");
            sb.Append(file.version.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"booleans\":[");
            ManagerBooleanOptionRecord[] items = file.booleans ?? new ManagerBooleanOptionRecord[0];
            for (int i = 0; i < items.Length; i++)
            {
                if (i > 0) sb.Append(',');
                ManagerBooleanOptionRecord r = items[i];
                if (r == null) { sb.Append("null"); continue; }
                sb.Append("{\"id\":"); AppendNullableString(sb, r.id);
                sb.Append(",\"owner\":"); AppendNullableString(sb, r.owner);
                sb.Append(",\"label\":"); AppendNullableString(sb, r.label);
                sb.Append(",\"description\":"); AppendNullableString(sb, r.description);
                sb.Append(",\"value\":"); sb.Append(r.value ? "true" : "false");
                sb.Append(",\"defaultValue\":"); sb.Append(r.defaultValue ? "true" : "false");
                sb.Append(",\"requiresRestart\":"); sb.Append(r.requiresRestart ? "true" : "false");
                sb.Append(",\"sortOrder\":"); sb.Append(r.sortOrder.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendNullableString(StringBuilder sb, string value)
        {
            if (value == null) sb.Append("null");
            else SimpleJsonParser.AppendEscapedString(sb, value);
        }

        private static string ResolveBinDirectory()
        {
            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string smmDir = Path.Combine(exeDir, "SMM");
            return Directory.Exists(smmDir) ? Path.Combine(smmDir, "bin") : Path.Combine(exeDir, "bin");
        }

        private static int CompareOptions(ManagerBooleanOptionRecord left, ManagerBooleanOptionRecord right)
        {
            if (left == null && right == null) return 0;
            if (left == null) return 1;
            if (right == null) return -1;
            int sort = left.sortOrder.CompareTo(right.sortOrder);
            if (sort != 0) return sort;
            sort = string.Compare(left.owner ?? string.Empty, right.owner ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            return sort != 0 ? sort : string.Compare(left.label ?? left.id, right.label ?? right.id, StringComparison.OrdinalIgnoreCase);
        }
    }
}
