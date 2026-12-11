using System;
using System.Drawing;
using System.Windows.Forms;

namespace Manager.Controls
{
    /// <summary>
    /// Delegate for string-based events (requires custom delegate for .NET 3.5)
    /// </summary>
    public delegate void StringEventHandler(object sender, string value);

    public class SearchBox : UserControl
    {
        private TextBox _textBox;
        private Button _clearButton;
        private string _placeholder = "Search mods...";
        private bool _showingPlaceholder = true;
        private Timer _debounceTimer;
        
        /// <summary>
        /// Raised when search text changes (debounced by 300ms)
        /// </summary>
        public event StringEventHandler SearchChanged;
        
        /// <summary>
        /// Raised immediately when search text changes
        /// </summary>
        public event StringEventHandler SearchTextChanged;

        public string SearchText
        {
            get { return _showingPlaceholder ? string.Empty : _textBox.Text; }
            set
            {
                if (string.Equals(SearchText, value ?? string.Empty, StringComparison.Ordinal))
                    return;

                _showingPlaceholder = false;
                _textBox.ForeColor = ForeColor;
                _textBox.Text = value ?? string.Empty;
                if (!_textBox.Focused && _textBox.Text.Length == 0)
                    ShowPlaceholder();
            }
        }

        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value;
                if (_showingPlaceholder)
                    _textBox.Text = _placeholder;
            }
        }

        public SearchBox()
        {
            InitializeComponent();
            SetupDebounce();
        }

        private void InitializeComponent()
        {
            this.Height = 28;
            this.MinimumSize = new Size(150, 28);
            this.Padding = new Padding(0);

            // Text input
            _textBox = new TextBox();
            _textBox.BorderStyle = BorderStyle.None;
            _textBox.Font = new Font("Segoe UI", 10f);
            _textBox.Location = new Point(28, 5);
            _textBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _textBox.Enter += TextBox_Enter;
            _textBox.Leave += TextBox_Leave;
            _textBox.TextChanged += TextBox_TextChanged;
            _textBox.KeyDown += TextBox_KeyDown;

            // Clear button
            _clearButton = new Button();
            _clearButton.Text = "×";
            _clearButton.FlatStyle = FlatStyle.Flat;
            _clearButton.Size = new Size(20, 20);
            _clearButton.Cursor = Cursors.Hand;
            _clearButton.Visible = false;
            _clearButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _clearButton.FlatAppearance.BorderSize = 0;
            _clearButton.Click += ClearButton_Click;
            _clearButton.AccessibleName = "Clear filter";
            _clearButton.TabStop = false;
            _textBox.GotFocus += delegate { Invalidate(); };
            _textBox.LostFocus += delegate { Invalidate(); };

            this.Controls.Add(_textBox);
            this.Controls.Add(_clearButton);

            // Initial layout
            ShowPlaceholder();
            this.Resize += SearchBox_Resize;
            _textBox.FontChanged += SearchBox_Resize;
            SearchBox_Resize(this, EventArgs.Empty);
        }

        private void SearchBox_Resize(object sender, EventArgs e)
        {
            int fieldHeight = _textBox.PreferredHeight;
            _clearButton.Size = new Size(fieldHeight + 4, fieldHeight + 4);
            _clearButton.Location = new Point(Width - _clearButton.Width - 3, (Height - _clearButton.Height) / 2);
            _textBox.SetBounds(28, (Height - fieldHeight) / 2, Math.Max(0, _clearButton.Left - 31), fieldHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            
            ThemePalette palette = ManagerTheme.Current;
            using (var pen = new Pen(_textBox.Focused ? palette.AccentText : palette.BorderStrong, 1))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }

            // Magnifier glyph.
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cy = Height / 2;
            using (var glyph = new Pen(palette.TextMuted, 1.6f))
            {
                e.Graphics.DrawEllipse(glyph, 8, cy - 6, 9, 9);
                e.Graphics.DrawLine(glyph, 16, cy + 2, 20, cy + 6);
            }
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        }

        private void SetupDebounce()
        {
            _debounceTimer = new Timer();
            _debounceTimer.Interval = 300;
            _debounceTimer.Tick += DebounceTimer_Tick;
        }

        private void DebounceTimer_Tick(object sender, EventArgs e)
        {
            _debounceTimer.Stop();
            if (SearchChanged != null)
                SearchChanged(this, SearchText);
        }

        private void TextBox_Enter(object sender, EventArgs e)
        {
            if (_showingPlaceholder)
            {
                HidePlaceholder();
            }
        }

        private void TextBox_Leave(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_textBox.Text))
            {
                ShowPlaceholder();
            }
        }

        private void TextBox_TextChanged(object sender, EventArgs e)
        {
            if (!_showingPlaceholder)
            {
                _clearButton.Visible = !string.IsNullOrEmpty(_textBox.Text);
                if (SearchTextChanged != null)
                    SearchTextChanged(this, _textBox.Text);
                
                // Restart debounce timer
                _debounceTimer.Stop();
                _debounceTimer.Start();
            }
        }

        private void TextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && SearchText.Length > 0)
            {
                Clear();
                e.SuppressKeyPress = true;
            }
        }

        private void ClearButton_Click(object sender, EventArgs e)
        {
            _textBox.Focus();
            Clear();
        }

        public void Clear()
        {
            if (SearchText.Length == 0 && !_debounceTimer.Enabled)
                return;

            SearchText = string.Empty;
            _debounceTimer.Stop();
            if (SearchChanged != null)
                SearchChanged(this, string.Empty);
        }

        private void ShowPlaceholder()
        {
            _showingPlaceholder = true;
            _textBox.Text = _placeholder;
            _textBox.ForeColor = ManagerTheme.Current.TextMuted;
        }

        private void HidePlaceholder()
        {
            _textBox.Text = string.Empty;
            _showingPlaceholder = false;
            _textBox.ForeColor = this.ForeColor;
        }

        /// <summary>
        /// Apply theme colors
        /// </summary>
        public void ApplyTheme(bool isDark)
        {
            ThemePalette palette = ManagerTheme.Current;
            this.BackColor = palette.Input;
            this.ForeColor = palette.Text;
            _textBox.BackColor = palette.Input;
            _textBox.ForeColor = _showingPlaceholder ? palette.TextMuted : palette.Text;
            _clearButton.BackColor = palette.Input;
            _clearButton.ForeColor = palette.TextMuted;
            _clearButton.FlatAppearance.MouseOverBackColor = palette.SurfaceHover;
            Invalidate();
        }

        /// <summary>Names the inner text field for screen readers.</summary>
        public void SetFieldName(string name)
        {
            _textBox.AccessibleName = name;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && _debounceTimer != null)
            {
                _debounceTimer.Dispose();
                _debounceTimer = null;
            }
            base.Dispose(disposing);
        }
    }
}
