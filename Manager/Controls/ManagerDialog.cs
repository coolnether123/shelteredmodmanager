using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Manager.Core.Services;
using System.Windows.Forms;

namespace Manager.Controls
{
    /// <summary>
    /// Themed replacement for message boxes that need more than a sentence:
    /// a heading, a message, an optional list, check box or text field, and
    /// buttons. Build it, then call <see cref="Form.ShowDialog(IWin32Window)"/>.
    /// </summary>
    public sealed class ManagerDialog : Form
    {
        private readonly TableLayoutPanel _body;
        private readonly FlowLayoutPanel _buttons;
        private bool _hasPrimary;

        public ManagerDialog(string windowTitle, string heading, string message)
        {
            Text = windowTitle ?? "Sheltered Mod Manager";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = ManagerTheme.UiFont(9f);
            Padding = new Padding(0);
            KeyPreview = true;

            _body = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(22, 18, 22, 16),
                Margin = new Padding(0),
                Dock = DockStyle.Fill,
                MaximumSize = new Size(560, 0)
            };
            _body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 516f));

            if (!string.IsNullOrEmpty(heading))
            {
                Label title = UiFactory.Heading(heading, 13f);
                title.MaximumSize = new Size(516, 0);
                title.Margin = new Padding(0, 0, 0, 8);
                AddRow(title);
            }
            if (!string.IsNullOrEmpty(message))
            {
                Label text = UiFactory.Text(message, ThemeRole.Default, 9.5f, false);
                text.MaximumSize = new Size(516, 0);
                text.Margin = new Padding(0, 0, 0, 12);
                AddRow(text);
            }

            _buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                WrapContents = true,
                Margin = new Padding(0, 6, 0, 0),
                Padding = new Padding(0)
            };
            ManagerTheme.SetRole(this, ThemeRole.Window);
            Controls.Add(_body);
            HandleCreated += delegate { ManagerTheme.ApplyTitleBar(this); };
        }

        /// <summary>A read-only list, one entry per line, that scrolls when long.</summary>
        public TextBox AddLines(IList<string> lines)
        {
            // Entries may span several lines (a name, then a detail line).
            int visualLines = 0;
            if (lines != null)
                foreach (string line in lines)
                    visualLines += (line ?? string.Empty).Split('\n').Length;
            TextBox box = UiFactory.MultilineField(Math.Max(2, Math.Min(10, visualLines)));
            box.ReadOnly = true;
            box.WordWrap = true;
            box.Text = lines == null ? string.Empty : string.Join(Environment.NewLine, ToArray(lines));
            box.AccessibleName = "Details";
            Control frame = UiFactory.Framed(box);
            frame.Dock = DockStyle.None;
            frame.Width = 516;
            frame.Margin = new Padding(0, 0, 0, 12);
            AddRow(frame);
            return box;
        }

        public CheckBox AddCheck(string text, bool isChecked)
        {
            ThemedCheckBox check = new ThemedCheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 12)
            };
            AddRow(check);
            return check;
        }

        internal static IList<ArchiveMod> SelectArchiveMods(IWin32Window owner, IList<ArchiveMod> mods, IList<string> versions)
        {
            using (var dialog = new ManagerDialog("Install mods", "Choose mods to install",
                "Choose which mods from this ZIP to install."))
            {
                if (versions.Count > 0)
                    dialog.AddLines(versions);

                var list = new FlowLayoutPanel
                {
                    Width = 516,
                    Height = Math.Min(8, mods.Count) * 44 + 3,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    AutoScroll = true,
                    Margin = new Padding(0, 0, 0, 12)
                };
                var checks = new List<CheckBox>();
                foreach (ArchiveMod mod in mods)
                {
                    var check = new ThemedCheckBox
                    {
                        Text = mod.Name + Environment.NewLine + mod.Version + "  |  " + mod.Author,
                        Checked = true,
                        Width = 484,
                        Height = 40,
                        Margin = new Padding(4, 0, 0, 4)
                    };
                    checks.Add(check);
                    list.Controls.Add(check);
                }
                dialog.AddRow(list);
                var install = dialog.AddButton("Install selected", DialogResult.OK, ActionButtonKind.Primary);
                dialog.AddButton("Cancel", DialogResult.Cancel, ActionButtonKind.Quiet);
                foreach (CheckBox check in checks)
                    check.CheckedChanged += delegate { install.Enabled = checks.Any(item => item.Checked); };

                if (dialog.ShowDialog(owner) != DialogResult.OK)
                    return null;
                return mods.Where((mod, index) => checks[index].Checked).ToArray();
            }
        }

        public TextBox AddTextInput(string label, string value)
        {
            Label caption = UiFactory.Text(label, ThemeRole.Default, 9f, false);
            caption.Margin = new Padding(0, 0, 0, 4);
            AddRow(caption);
            TextBox box = UiFactory.TextField();
            box.Text = value ?? string.Empty;
            box.AccessibleName = UiFactory.StripMnemonic(label);
            Control frame = UiFactory.Framed(box);
            frame.Dock = DockStyle.None;
            frame.Width = 516;
            frame.Margin = new Padding(0, 0, 0, 12);
            AddRow(frame);
            Shown += delegate { box.Focus(); box.SelectAll(); };
            return box;
        }

        /// <summary>
        /// Adds a button. Buttons appear right to left in the order added; the
        /// first primary one answers Enter, and a Cancel result answers Esc.
        /// </summary>
        public ActionButton AddButton(string text, DialogResult result, ActionButtonKind kind)
        {
            ActionButton button = UiFactory.Button(text, kind, null);
            button.DialogResult = result;
            button.Margin = new Padding(8, 0, 0, 6);
            button.MinimumSize = new Size(88, 32);
            _buttons.Controls.Add(button);
            for (int i = 0; i < _buttons.Controls.Count; i++)
                _buttons.Controls[i].TabIndex = _buttons.Controls.Count - i - 1;
            if (kind == ActionButtonKind.Primary && !_hasPrimary)
            {
                _hasPrimary = true;
                AcceptButton = button;
            }
            if (result == DialogResult.Cancel || result == DialogResult.No && CancelButton == null)
                CancelButton = button;
            return button;
        }

        protected override void OnLoad(EventArgs e)
        {
            AddRow(_buttons);
            ManagerTheme.Apply(this);
            BackColor = ManagerTheme.Current.Window;
            base.OnLoad(e);
            if (AcceptButton is Control)
                ActiveControl = (Control)AcceptButton;
            else if (CancelButton is Control)
                ActiveControl = (Control)CancelButton;
        }

        internal static bool Confirm(IWin32Window owner, string title, string message, string action, ActionButtonKind kind)
        {
            using (ManagerDialog dialog = new ManagerDialog(title, title, message))
            {
                dialog.AddButton(action, DialogResult.Yes, kind);
                dialog.AddButton("Cancel", DialogResult.Cancel, ActionButtonKind.Quiet);
                return dialog.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        internal static void ShowNotice(IWin32Window owner, string title, string message)
        {
            using (ManagerDialog dialog = new ManagerDialog(title, title, message))
            {
                dialog.AddButton("Close", DialogResult.OK, ActionButtonKind.Primary);
                dialog.ShowDialog(owner);
            }
        }

        private void AddRow(Control control)
        {
            int row = _body.RowCount;
            _body.RowCount = row + 1;
            _body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _body.Controls.Add(control, 0, row);
        }

        private static string[] ToArray(IList<string> lines)
        {
            string[] result = new string[lines.Count];
            lines.CopyTo(result, 0);
            return result;
        }
    }
}
