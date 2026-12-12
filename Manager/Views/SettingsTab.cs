using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Manager.Controls;
using Manager.Core.Models;
using Manager.Core.Services;
using ModAPI.Core;

namespace Manager.Views
{
    public delegate void SettingsChangedHandler(AppSettings settings);
    public delegate void DarkModeChangedHandler(bool isDark);
    public delegate void ResetWindowRequestedHandler();
    public delegate void NexusOAuthRequestedHandler();

    // Section taxonomy: where each kind of setting belongs.
    //
    // The tab is one vertical scroll of labelled sections. Each section is
    // built in a Build<Section>Controls() helper, positioned in a matching
    // Layout<Section>Section() helper (SettingsTab.Layout.cs) and coloured in
    // ApplyTheme() (SettingsTab.Theme.cs). When you add a setting, drop it in
    // the section it belongs to and follow that section's existing pattern.
    //
    //   1. Appearance      Visual preferences for the manager UI itself
    //                      (such as dark mode). These settings do not change game behavior.
    //   2. Saves           How the manager touches the player's save files
    //                      (auto-organize slots, backup retention).
    //   3. Startup & Performance  Optional game startup and loading improvements.
    //   4. Nexus           Nexus Mods integration: enable switch, OAuth session,
    //                      account status, prerelease opt-in, and advanced
    //                      endpoint overrides. Everything here is gated by the
    //                      "Enable Nexus features" checkbox.
    //   5. Runtime Features Dynamic toggles registered by mods at runtime and
    //                      read back from ModAPI. This tab does not define them.
    //   6. Developer       Advanced diagnostic/safety-bypass switches, hidden
    //                      behind Developer Mode. Use this section only for settings
    //                      that normal players do not need, such as logging verbosity.
    //   7. Actions         Reset buttons. Always rendered last.
    //
    // Rule of thumb: if a setting drives a user-facing feature, it lives in
    // that feature's section, not in Developer. Developer is for diagnostics
    // and deliberate safety overrides only.
    public partial class SettingsTab : UserControl
    {
        // Scroll host + inner content surface that every section is placed on.
        private Panel _scrollPanel;
        private Panel _contentPanel;
        private bool _initializingView;

        private void SettingsFieldLayoutChanged(object sender, EventArgs e)
        {
            if (!_suppressEvents)
                UpdateDynamicLayout();
        }

        // 1. Appearance
        private Label _themeLabel;
        private CheckBox _darkModeCheckBox;

        // 2. Saves
        private Label _savesLabel;
        private Label _autoCondenseLabel;
        private ComboBox _autoCondenseCombo;
        private Label _saveBackupRetentionLabel;
        private ComboBox _saveBackupRetentionCombo;
        private Label _saveBackupRetentionCountLabel;
        private NumericUpDown _saveBackupRetentionCountNumeric;
        private Button _restoreFirstRunButton;
        private Button _tidyOldInstallButton;
        private bool _hasImportedFolders;
        private bool _hasFirstRunBackup;

        // 3. Startup & Performance
        private Label _performanceLabel;
        private CheckBox _enableVanillaPerfFixesCheckBox;
        private CheckBox _skipIntroLogosCheckBox;
        private CheckBox _fastLoadingTransitionsCheckBox;

        // 4. Nexus
        private Label _nexusLabel;
        private CheckBox _enableNexusCheckBox;
        private Button _nexusOAuthSignInButton;
        private Button _nexusOAuthSignOutButton;
        private Label _nexusOAuthStatusLabel;
        private TextBox _nexusApiKeyTextBox;
        private LinkLabel _nexusApiKeyPageLink;
        private bool _nexusApiKeyStored;
        private bool _nexusApiKeyBusy;
        private Label _nexusAccountSummaryLabel;
        private Label _nexusDownloadSummaryLabel;
        private CheckBox _includeNexusPrereleaseCheckBox;
        private LinkLabel _nexusAdvancedToggleLink;
        private Panel _nexusAdvancedPanel;
        private Label _nexusDomainLabel;
        private TextBox _nexusDomainTextBox;
        private Label _managerNexusModIdLabel;
        private TextBox _managerNexusModIdTextBox;
        private Panel _separator;

        // 5. Runtime Features
        private Label _runtimeFeaturesLabel;
        private Button _runtimeFeaturesRefreshButton;
        private Panel _runtimeFeaturesPanel;
        private Label _runtimeFeaturesEmptyLabel;

        // 6. Developer
        private CheckBox _devModeCheckBox;
        private GroupBox _devSettingsGroup;
        private CheckBox _verboseLoggingCheckBox;
        private Label _debugLogScopeLabel;
        private ComboBox _debugLogScopeCombo;
        private CheckBox _skipHarmonyCheckBox;
        private CheckBox _ignoreOrderCheckBox;

        // 7. Actions
        private Button _resetButton;
        private Button _resetWindowButton;

        // Shared infrastructure
        private Timer _saveDebounceTimer;
        private AppSettings _settings;
        private NexusAccountStatus _nexusAccountStatus;
        private bool _isDarkMode = ManagerTheme.IsDark;
        private bool _suppressEvents;
        private bool _showAdvancedNexusOptions;
        private bool _nexusOAuthRegistrationAvailable;
        private ToolTip _helpToolTip;
        private ManagerBooleanOptionsService _runtimeOptionsServiceInstance;
        private ManagerBooleanOptionsService _runtimeOptionsService
        {
            get
            {
                if (_runtimeOptionsServiceInstance == null)
                    _runtimeOptionsServiceInstance = new ManagerBooleanOptionsService();
                return _runtimeOptionsServiceInstance;
            }
        }
        private readonly List<CheckBox> _runtimeFeatureCheckBoxes = new List<CheckBox>();
        private IList<ManagerBooleanOptionRecord> _runtimeOptions = new List<ManagerBooleanOptionRecord>();

        public event SettingsChangedHandler SettingsChanged;
        public event DarkModeChangedHandler DarkModeChanged;
        public event ResetWindowRequestedHandler ResetWindowRequested;
        public event NexusOAuthRequestedHandler NexusOAuthSignInRequested;
        public event NexusOAuthRequestedHandler NexusOAuthSignOutRequested;
        public event Action<string> NexusApiKeySubmitted;
        internal event Action RestoreFirstRunRequested;
        internal event Action TidyOldInstallRequested;

        internal void SetFirstRunActions(bool hasBackup, bool hasImportedFolders)
        {
            _hasImportedFolders = hasImportedFolders;
            _hasFirstRunBackup = hasBackup;
            if (_restoreFirstRunButton == null)
                return;
            _restoreFirstRunButton.Enabled = hasBackup;
            _tidyOldInstallButton.Visible = hasImportedFolders;
            if (!_initializingView)
                UpdateDynamicLayout();
        }

        protected override void OnLoad(EventArgs e)
        {
            if (_scrollPanel == null)
            {
                _initializingView = true;
                try
                {
                    InitializeComponent();
                    SetupSaveDebounce();
                    WireEvents();
                    SetFirstRunActions(_hasFirstRunBackup, _hasImportedFolders);
                    LoadFromSettings();
                    ApplyTheme(_isDarkMode);
                }
                finally
                {
                    _initializingView = false;
                }
                UpdateDynamicLayout();
            }
            base.OnLoad(e);
        }

        public void Initialize(AppSettings settings)
        {
            _settings = settings;
            if (_scrollPanel != null)
                LoadFromSettings();
        }

        public void SetNexusAccountStatus(NexusAccountStatus status)
        {
            _nexusAccountStatus = status;
            if (_scrollPanel != null)
                UpdateNexusStatusLabels();
        }

        public void SetNexusOAuthRegistrationAvailable(bool available)
        {
            _nexusOAuthRegistrationAvailable = available;
            if (_scrollPanel != null)
            {
                UpdateNexusOAuthControls();
                UpdateDynamicLayout();
            }
        }

        internal void SetNexusApiKeyStored(bool stored)
        {
            _nexusApiKeyStored = stored;
            if (_scrollPanel != null)
                UpdateNexusOAuthControls();
        }

        internal void SetNexusApiKeyBusy(bool busy)
        {
            _nexusApiKeyBusy = busy;
            if (_scrollPanel != null)
                UpdateNexusOAuthControls();
        }

        private void InitializeComponent()
        {
            SuspendLayout();
            Padding = new Padding(0);
            AutoScroll = false;

            _scrollPanel = new Panel();
            _scrollPanel.Dock = DockStyle.Fill;
            _scrollPanel.AutoScroll = true;
            _scrollPanel.BorderStyle = BorderStyle.None;

            _contentPanel = new Panel();
            _contentPanel.Location = new Point(0, 0);
            _contentPanel.Size = new Size(SettingsTabLayout.MinContentWidth, 600);
            _contentPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            _scrollPanel.SuspendLayout();
            _contentPanel.SuspendLayout();

            // Tooltip host is created first: section builders attach hints as they
            // create controls, keeping each hint next to the control it describes.
            _helpToolTip = new ToolTip();
            _helpToolTip.AutoPopDelay = 12000;
            _helpToolTip.InitialDelay = 350;
            _helpToolTip.ReshowDelay = 200;
            _helpToolTip.ShowAlways = true;

            // Build each section top-to-bottom in the same order it renders.
            BuildAppearanceControls();
            BuildSavesControls();
            BuildPerformanceControls();
            BuildNexusControls();
            BuildRuntimeFeaturesControls();
            BuildDeveloperControls();
            BuildActionControls();

            AddSectionControlsToContentPanel();
            foreach (Control control in _contentPanel.Controls)
                control.FontChanged += SettingsFieldLayoutChanged;
            _nexusAccountSummaryLabel.TextChanged += SettingsFieldLayoutChanged;
            _nexusDownloadSummaryLabel.TextChanged += SettingsFieldLayoutChanged;
            _nexusOAuthSignInButton.TextChanged += SettingsFieldLayoutChanged;
            _nexusOAuthSignOutButton.TextChanged += SettingsFieldLayoutChanged;

            _scrollPanel.Controls.Add(_contentPanel);
            Controls.Add(_scrollPanel);
            _contentPanel.ResumeLayout(false);
            _scrollPanel.ResumeLayout(false);
            ResumeLayout(true);
        }

        // 1. Appearance
        // Manager-UI look only. Add purely cosmetic toggles here.
        private void BuildAppearanceControls()
        {
            _themeLabel = new Label();
            _themeLabel.Text = "APPEARANCE";
            _themeLabel.Font = ManagerTheme.Display(10f);
            _themeLabel.AutoSize = true;

            _darkModeCheckBox = new ThemedCheckBox();
            _darkModeCheckBox.Text = "Dark mode";
            _darkModeCheckBox.Font = ManagerTheme.UiFont(10f);
            _darkModeCheckBox.AutoSize = true;
        }

        // 2. Saves
        // Anything that changes how the manager treats the player's save
        // files: slot organization and pre-overwrite backup retention.
        private void BuildSavesControls()
        {
            _savesLabel = new Label();
            _savesLabel.Text = "SAVES";
            _savesLabel.Font = ManagerTheme.Display(10f);
            _savesLabel.AutoSize = true;

            _autoCondenseLabel = new Label();
            _autoCondenseLabel.Text = "Organize save slots";
            _autoCondenseLabel.Font = ManagerTheme.UiFont(10f);
            _autoCondenseLabel.AutoSize = true;

            _autoCondenseCombo = new ThemedComboBox();
            _autoCondenseCombo.Font = ManagerTheme.UiFont(10f);
            _autoCondenseCombo.Width = 240;
            _autoCondenseCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _autoCondenseCombo.Items.AddRange(new object[] { "Ask each time", "Always organize", "Never organize" });
            _autoCondenseCombo.SelectedIndex = 0;

            _saveBackupRetentionLabel = new Label();
            _saveBackupRetentionLabel.Text = "Save backups";
            _saveBackupRetentionLabel.Font = ManagerTheme.UiFont(10f);
            _saveBackupRetentionLabel.AutoSize = true;

            _saveBackupRetentionCombo = new ThemedComboBox();
            _saveBackupRetentionCombo.Font = ManagerTheme.UiFont(10f);
            _saveBackupRetentionCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _saveBackupRetentionCombo.Items.AddRange(new object[] { "Keep limited snapshots", "No automatic backups", "Keep all snapshots" });
            _saveBackupRetentionCombo.SelectedIndex = 0;
            _helpToolTip.SetToolTip(_saveBackupRetentionCombo, "Choose how many backups to keep before the game overwrites a save.");

            _saveBackupRetentionCountLabel = new Label();
            _saveBackupRetentionCountLabel.Text = "Backups per save";
            _saveBackupRetentionCountLabel.Font = ManagerTheme.UiFont(10f);
            _saveBackupRetentionCountLabel.AutoSize = true;

            _saveBackupRetentionCountNumeric = new ThemedNumericUpDown();
            _saveBackupRetentionCountNumeric.Font = ManagerTheme.UiFont(10f);
            _saveBackupRetentionCountNumeric.Minimum = 1;
            _saveBackupRetentionCountNumeric.Maximum = 999;
            _saveBackupRetentionCountNumeric.Value = AppSettings.DefaultSaveBackupRetention;
            _saveBackupRetentionCountNumeric.Width = 80;
            _helpToolTip.SetToolTip(_saveBackupRetentionCountNumeric, "Number of unpinned snapshots to keep for each save timeline.");

            _restoreFirstRunButton = UiFactory.Button("Restore pre-2.0 backup", ActionButtonKind.Secondary,
                delegate { RestoreFirstRunRequested?.Invoke(); });
            _restoreFirstRunButton.Enabled = false;
            _tidyOldInstallButton = UiFactory.Button("Tidy up old 1.2.2 files", ActionButtonKind.Secondary,
                delegate { TidyOldInstallRequested?.Invoke(); });
            _tidyOldInstallButton.Visible = false;
        }

        // 3. Startup & Performance
        private void BuildPerformanceControls()
        {
            _performanceLabel = new Label
            {
                Text = "STARTUP & PERFORMANCE",
                Font = ManagerTheme.Display(10f),
                AutoSize = true,
                UseMnemonic = false
            };

            _enableVanillaPerfFixesCheckBox = CreatePerformanceCheckBox(
                "Optimize game loading and map performance",
                "Fixes slow save reading, extra map memory use, and extra background logging while keeping gameplay identical. Turn off if troubleshooting.");
            _enableVanillaPerfFixesCheckBox.Checked = true;
            _skipIntroLogosCheckBox = CreatePerformanceCheckBox(
                "Skip intro logos and legal screens",
                "Go straight to the main menu once mods finish loading.");
            _fastLoadingTransitionsCheckBox = CreatePerformanceCheckBox(
                "Faster loading screen transitions",
                "Shortens fade animations and extra waits when loading, starting, or exiting a game.");
        }

        private CheckBox CreatePerformanceCheckBox(string text, string tooltip)
        {
            var checkBox = new ThemedCheckBox
            {
                Text = text,
                Font = ManagerTheme.UiFont(10f),
                AutoSize = true
            };
            _helpToolTip.SetToolTip(checkBox, tooltip);
            return checkBox;
        }

        // 4. Nexus
        // Nexus Mods integration. The enable checkbox gates every other
        // control in this section (see SetNexusInputsEnabled). Rarely-touched
        // endpoint overrides live behind the "Advanced" collapsible panel.
        private void BuildNexusControls()
        {
            _nexusLabel = new Label();
            _nexusLabel.Text = "NEXUS";
            _nexusLabel.Font = ManagerTheme.Display(10f);
            _nexusLabel.AutoSize = true;

            _enableNexusCheckBox = new ThemedCheckBox();
            _enableNexusCheckBox.Text = "Enable Nexus features";
            _enableNexusCheckBox.Font = ManagerTheme.UiFont(10f);
            _enableNexusCheckBox.AutoSize = true;

            _nexusOAuthSignInButton = new ActionButton { Kind = ActionButtonKind.Primary };
            _nexusOAuthSignInButton.Text = "Sign in to Nexus";
            _nexusOAuthSignInButton.Font = ManagerTheme.UiFont(9f, FontStyle.Bold);
            _nexusOAuthSignInButton.Size = new Size(150, 29);
            _nexusOAuthSignInButton.FlatStyle = FlatStyle.Flat;
            _nexusOAuthSignInButton.Cursor = Cursors.Hand;
            _helpToolTip.SetToolTip(_nexusOAuthSignInButton, "Sign in securely through Nexus in your browser.");

            _nexusOAuthSignOutButton = new ActionButton { Kind = ActionButtonKind.Secondary };
            _nexusOAuthSignOutButton.Text = "Sign out";
            _nexusOAuthSignOutButton.Font = ManagerTheme.UiFont(9f, FontStyle.Bold);
            _nexusOAuthSignOutButton.Size = new Size(95, 29);
            _nexusOAuthSignOutButton.FlatStyle = FlatStyle.Flat;
            _nexusOAuthSignOutButton.Cursor = Cursors.Hand;

            _nexusOAuthStatusLabel = new Label();
            _nexusOAuthStatusLabel.Font = ManagerTheme.UiFont(8.5f);
            _nexusOAuthStatusLabel.AutoSize = false;
            _nexusOAuthStatusLabel.Size = new Size(680, 35);
            _nexusOAuthStatusLabel.Text = "Nexus sign-in is not available yet.";

            _nexusApiKeyTextBox = new ThemedTextBox
            {
                Width = 280,
                Font = ManagerTheme.UiFont(10f),
                UseSystemPasswordChar = true,
                AccessibleName = "Personal Nexus API key"
            };
            _nexusApiKeyPageLink = new ThemedLinkLabel
            {
                Text = "Get your personal API key from Nexus Mods",
                AutoSize = true,
                Font = ManagerTheme.UiFont(9f)
            };
            _nexusApiKeyPageLink.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start("https://www.nexusmods.com/users/myaccount?tab=api"); }
                catch (System.ComponentModel.Win32Exception)
                {
                    MessageBox.Show("Open Nexus Mods account settings in your browser and choose API access.");
                }
            };
            _nexusApiKeyTextBox.TextChanged += delegate { UpdateNexusOAuthControls(); };

            _nexusAccountSummaryLabel = new Label();
            _nexusAccountSummaryLabel.Font = ManagerTheme.UiFont(9f, FontStyle.Bold);
            _nexusAccountSummaryLabel.AutoSize = false;
            _nexusAccountSummaryLabel.Size = new Size(680, 22);
            _nexusAccountSummaryLabel.Text = "Nexus account: not checked.";

            _nexusDownloadSummaryLabel = new Label();
            _nexusDownloadSummaryLabel.Font = ManagerTheme.UiFont(9f);
            _nexusDownloadSummaryLabel.AutoSize = false;
            _nexusDownloadSummaryLabel.Size = new Size(680, 38);
            _nexusDownloadSummaryLabel.Text = "Browse mods and check for updates without signing in. Sign in to install mods from Nexus. Nexus may ask you to approve individual downloads.";

            // Update-channel opt-in: lives with Nexus (not Developer) because it
            // changes which Nexus files surface as available updates.
            _includeNexusPrereleaseCheckBox = new ThemedCheckBox();
            _includeNexusPrereleaseCheckBox.Text = "Include Nexus prereleases when checking for updates";
            _includeNexusPrereleaseCheckBox.Font = ManagerTheme.UiFont(10f);
            _includeNexusPrereleaseCheckBox.AutoSize = true;
            _helpToolTip.SetToolTip(_includeNexusPrereleaseCheckBox, "Also inspect Nexus file versions so beta/prerelease uploads can appear as updates.");

            _nexusAdvancedToggleLink = new ThemedLinkLabel();
            _nexusAdvancedToggleLink.Text = "Show advanced Nexus options";
            _nexusAdvancedToggleLink.Font = ManagerTheme.UiFont(9f);
            _nexusAdvancedToggleLink.AutoSize = true;
            _helpToolTip.SetToolTip(_nexusAdvancedToggleLink, "Show Nexus settings for advanced users.");

            // Advanced panel: endpoint overrides most users never touch.
            _nexusAdvancedPanel = new Panel();
            _nexusAdvancedPanel.BorderStyle = BorderStyle.FixedSingle;
            _nexusAdvancedPanel.Size = new Size(420, 76);
            _nexusAdvancedPanel.Visible = false;

            _nexusDomainLabel = new Label();
            _nexusDomainLabel.Text = "Game Domain:";
            _nexusDomainLabel.Font = ManagerTheme.UiFont(9f);
            _nexusDomainLabel.AutoSize = true;
            _nexusDomainLabel.Location = new Point(12, 12);

            _nexusDomainTextBox = new ThemedTextBox();
            _nexusDomainTextBox.Font = ManagerTheme.UiFont(9f);
            _nexusDomainTextBox.Location = new Point(130, 9);
            _nexusDomainTextBox.Width = 170;

            _managerNexusModIdLabel = new Label();
            _managerNexusModIdLabel.Text = "Manager Mod ID:";
            _managerNexusModIdLabel.Font = ManagerTheme.UiFont(9f);
            _managerNexusModIdLabel.AutoSize = true;
            _managerNexusModIdLabel.Location = new Point(12, 44);

            _managerNexusModIdTextBox = new ThemedTextBox();
            _managerNexusModIdTextBox.Font = ManagerTheme.UiFont(9f);
            _managerNexusModIdTextBox.Location = new Point(130, 41);
            _managerNexusModIdTextBox.Width = 170;

            _nexusAdvancedPanel.Controls.Add(_nexusDomainLabel);
            _nexusAdvancedPanel.Controls.Add(UiFactory.Framed(_nexusDomainTextBox));
            _nexusAdvancedPanel.Controls.Add(_managerNexusModIdLabel);
            _nexusAdvancedPanel.Controls.Add(UiFactory.Framed(_managerNexusModIdTextBox));

            // Divider closing out the Nexus section.
            _separator = new Panel();
            _separator.Height = 1;
            _separator.Width = 700;
        }

        // 5. Runtime Features
        // Mod-registered toggles loaded from ModAPI at runtime. The checkboxes
        // themselves are created dynamically in RebuildRuntimeFeatureControls.
        private void BuildRuntimeFeaturesControls()
        {
            _runtimeFeaturesLabel = new Label();
            _runtimeFeaturesLabel.Text = "RUNTIME FEATURES";
            _runtimeFeaturesLabel.Font = ManagerTheme.Display(10f);
            _runtimeFeaturesLabel.AutoSize = true;

            _runtimeFeaturesRefreshButton = new ActionButton { Kind = ActionButtonKind.Quiet };
            _runtimeFeaturesRefreshButton.Text = "Refresh";
            _runtimeFeaturesRefreshButton.Font = ManagerTheme.UiFont(8.5f, FontStyle.Bold);
            _runtimeFeaturesRefreshButton.Size = new Size(82, 27);
            _runtimeFeaturesRefreshButton.FlatStyle = FlatStyle.Flat;
            _runtimeFeaturesRefreshButton.Cursor = Cursors.Hand;

            _runtimeFeaturesPanel = new Panel();
            _runtimeFeaturesPanel.BorderStyle = BorderStyle.FixedSingle;
            _runtimeFeaturesPanel.Size = new Size(700, 70);

            _runtimeFeaturesEmptyLabel = new Label();
            _runtimeFeaturesEmptyLabel.Text = "No runtime feature toggles have been registered yet. Launch the game once to let ModAPI create them.";
            _runtimeFeaturesEmptyLabel.Font = ManagerTheme.UiFont(9f);
            _runtimeFeaturesEmptyLabel.AutoSize = false;
            _runtimeFeaturesEmptyLabel.Size = new Size(660, 36);
            _runtimeFeaturesEmptyLabel.Location = new Point(12, 12);
            _runtimeFeaturesPanel.Controls.Add(_runtimeFeaturesEmptyLabel);
        }

        // 6. Developer
        // Diagnostics and safety-check bypasses, hidden until Dev Mode is on.
        // Only put a setting here if a normal player never needs it and a wrong
        // value cannot corrupt saves or mods (logging, dependency/order skips).
        private void BuildDeveloperControls()
        {
            _devModeCheckBox = new ThemedCheckBox();
            _devModeCheckBox.Text = "Developer mode";
            _devModeCheckBox.Font = ManagerTheme.Semibold(10f);
            _devModeCheckBox.AutoSize = true;
            _helpToolTip.SetToolTip(_devModeCheckBox, "For mod makers: shows IDs, logs, runtime feature switches, Nexus developer options and advanced Content Workshop fields.");

            _devSettingsGroup = new GroupBox();
            _devSettingsGroup.Text = "Developer options";
            _devSettingsGroup.Font = ManagerTheme.UiFont(10f);
            _devSettingsGroup.Size = new Size(500, 160);
            _devSettingsGroup.Visible = false;

            _verboseLoggingCheckBox = new ThemedCheckBox();
            _verboseLoggingCheckBox.Text = "Debug logging";
            _verboseLoggingCheckBox.Font = ManagerTheme.UiFont(10f);
            _verboseLoggingCheckBox.AutoSize = true;
            _verboseLoggingCheckBox.Location = new Point(15, 25);

            _debugLogScopeLabel = new Label();
            _debugLogScopeLabel.Text = "Debug scope";
            _debugLogScopeLabel.Font = ManagerTheme.UiFont(9f);
            _debugLogScopeLabel.AutoSize = true;
            _debugLogScopeLabel.Location = new Point(35, 57);

            _debugLogScopeCombo = new ThemedComboBox();
            _debugLogScopeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _debugLogScopeCombo.Font = ManagerTheme.UiFont(9f);
            _debugLogScopeCombo.Items.Add("Mod logs only");
            _debugLogScopeCombo.Items.Add("All logs");
            _debugLogScopeCombo.SelectedIndex = 0;
            _debugLogScopeCombo.Location = new Point(130, 53);
            _debugLogScopeCombo.Size = new Size(170, 25);
            _helpToolTip.SetToolTip(_debugLogScopeCombo, "Mod logs only keeps plugin debug output and suppresses ModAPI/ShelteredAPI framework debug noise. All logs includes loader, patch, UI, save, and framework debug traces.");

            _skipHarmonyCheckBox = new ThemedCheckBox();
            _skipHarmonyCheckBox.Text = "Skip Harmony dependency check";
            _skipHarmonyCheckBox.Font = ManagerTheme.UiFont(10f);
            _skipHarmonyCheckBox.AutoSize = true;
            _skipHarmonyCheckBox.Location = new Point(15, 88);

            _ignoreOrderCheckBox = new ThemedCheckBox();
            _ignoreOrderCheckBox.Text = "Ignore load order checks";
            _ignoreOrderCheckBox.Font = ManagerTheme.UiFont(10f);
            _ignoreOrderCheckBox.AutoSize = true;
            _ignoreOrderCheckBox.Location = new Point(15, 118);

            _devSettingsGroup.Controls.Add(_verboseLoggingCheckBox);
            _devSettingsGroup.Controls.Add(_debugLogScopeLabel);
            _devSettingsGroup.Controls.Add(_debugLogScopeCombo);
            _devSettingsGroup.Controls.Add(_skipHarmonyCheckBox);
            _devSettingsGroup.Controls.Add(_ignoreOrderCheckBox);
        }

        // 7. Actions
        // Destructive/reset buttons. Always rendered last.
        private void BuildActionControls()
        {
            _resetButton = new ActionButton { Kind = ActionButtonKind.Secondary };
            _resetButton.Text = "Reset to defaults";
            _resetButton.Font = ManagerTheme.UiFont(10f);
            _resetButton.Size = new Size(140, 35);
            _resetButton.FlatStyle = FlatStyle.Flat;

            _resetWindowButton = new ActionButton { Kind = ActionButtonKind.Secondary };
            _resetWindowButton.Text = "Reset window layout";
            _resetWindowButton.Font = new Font("Segoe UI", 10f);
            _resetWindowButton.Size = new Size(190, 35);
            _resetWindowButton.FlatStyle = FlatStyle.Flat;
        }

        // Registers every section's controls on the scroll surface, in render
        // order. Section-internal children (dev group, advanced panel, runtime
        // panel) are already parented inside their own containers above.
        private void AddSectionControlsToContentPanel()
        {
            // 1. Appearance
            _contentPanel.Controls.Add(_themeLabel);
            _contentPanel.Controls.Add(_darkModeCheckBox);

            // 2. Saves
            _contentPanel.Controls.Add(_savesLabel);
            _contentPanel.Controls.Add(_autoCondenseLabel);
            _contentPanel.Controls.Add(_autoCondenseCombo);
            _contentPanel.Controls.Add(_saveBackupRetentionLabel);
            _contentPanel.Controls.Add(_saveBackupRetentionCombo);
            _contentPanel.Controls.Add(_saveBackupRetentionCountLabel);
            _contentPanel.Controls.Add(_saveBackupRetentionCountNumeric);
            _contentPanel.Controls.Add(_restoreFirstRunButton);
            _contentPanel.Controls.Add(_tidyOldInstallButton);

            // 3. Startup & Performance
            _contentPanel.Controls.Add(_performanceLabel);
            _contentPanel.Controls.Add(_enableVanillaPerfFixesCheckBox);
            _contentPanel.Controls.Add(_skipIntroLogosCheckBox);
            _contentPanel.Controls.Add(_fastLoadingTransitionsCheckBox);

            // 4. Nexus
            _contentPanel.Controls.Add(_nexusLabel);
            _contentPanel.Controls.Add(_enableNexusCheckBox);
            _contentPanel.Controls.Add(_nexusApiKeyPageLink);
            _contentPanel.Controls.Add(_nexusApiKeyTextBox);
            _contentPanel.Controls.Add(_nexusOAuthSignInButton);
            _contentPanel.Controls.Add(_nexusOAuthSignOutButton);
            _contentPanel.Controls.Add(_nexusOAuthStatusLabel);
            _contentPanel.Controls.Add(_nexusAccountSummaryLabel);
            _contentPanel.Controls.Add(_nexusDownloadSummaryLabel);
            _contentPanel.Controls.Add(_includeNexusPrereleaseCheckBox);
            _contentPanel.Controls.Add(_nexusAdvancedToggleLink);
            _contentPanel.Controls.Add(_nexusAdvancedPanel);
            _contentPanel.Controls.Add(_separator);

            // 5. Runtime Features
            _contentPanel.Controls.Add(_runtimeFeaturesLabel);
            _contentPanel.Controls.Add(_runtimeFeaturesRefreshButton);
            _contentPanel.Controls.Add(_runtimeFeaturesPanel);

            // 6. Developer
            _contentPanel.Controls.Add(_devModeCheckBox);
            _contentPanel.Controls.Add(_devSettingsGroup);

            // 7. Actions
            _contentPanel.Controls.Add(_resetButton);
            _contentPanel.Controls.Add(_resetWindowButton);
        }

        private void SetupSaveDebounce()
        {
            _saveDebounceTimer = new Timer();
            _saveDebounceTimer.Interval = 500;
            _saveDebounceTimer.Tick += SaveDebounceTimer_Tick;
        }

        private void WireEvents()
        {
            _darkModeCheckBox.CheckedChanged += DarkModeCheckBox_CheckedChanged;
            _devModeCheckBox.CheckedChanged += DevModeCheckBox_CheckedChanged;
            _verboseLoggingCheckBox.CheckedChanged += VerboseLoggingCheckBox_CheckedChanged;
            _debugLogScopeCombo.SelectedIndexChanged += DebugLogScopeCombo_SelectedIndexChanged;
            _skipHarmonyCheckBox.CheckedChanged += SkipHarmonyCheckBox_CheckedChanged;
            _ignoreOrderCheckBox.CheckedChanged += IgnoreOrderCheckBox_CheckedChanged;
            _includeNexusPrereleaseCheckBox.CheckedChanged += IncludeNexusPrereleaseCheckBox_CheckedChanged;
            _autoCondenseCombo.SelectedIndexChanged += AutoCondenseCombo_SelectedIndexChanged;
            _saveBackupRetentionCombo.SelectedIndexChanged += SaveBackupRetentionCombo_SelectedIndexChanged;
            _saveBackupRetentionCountNumeric.ValueChanged += SaveBackupRetentionCountNumeric_ValueChanged;
            _enableVanillaPerfFixesCheckBox.CheckedChanged += PerformanceCheckBox_CheckedChanged;
            _skipIntroLogosCheckBox.CheckedChanged += PerformanceCheckBox_CheckedChanged;
            _fastLoadingTransitionsCheckBox.CheckedChanged += PerformanceCheckBox_CheckedChanged;
            _enableNexusCheckBox.CheckedChanged += EnableNexusCheckBox_CheckedChanged;
            _nexusOAuthSignInButton.Click += NexusOAuthSignInButton_Click;
            _nexusOAuthSignOutButton.Click += NexusOAuthSignOutButton_Click;
            _nexusDomainTextBox.TextChanged += NexusDomainTextBox_TextChanged;
            _managerNexusModIdTextBox.TextChanged += ManagerNexusModIdTextBox_TextChanged;
            _nexusAdvancedToggleLink.LinkClicked += NexusAdvancedToggleLink_LinkClicked;
            _runtimeFeaturesRefreshButton.Click += RuntimeFeaturesRefreshButton_Click;
            _resetButton.Click += ResetButton_Click;
            _resetWindowButton.Click += ResetWindowButton_Click;
        }

        private void TriggerSave()
        {
            if (_suppressEvents)
                return;

            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }

        private bool ShouldIgnoreSettingsEvent()
        {
            return _suppressEvents || _settings == null;
        }

        private void SaveDebounceTimer_Tick(object sender, EventArgs e)
        {
            _saveDebounceTimer.Stop();
            UpdateSettingsFromUI();
            if (SettingsChanged != null)
                SettingsChanged(_settings);
        }

        private void SetNexusInputsEnabled(bool enabled)
        {
            UpdateNexusOAuthControls();
            SetLabelEnabled(_nexusOAuthStatusLabel, enabled);
            SetLabelEnabled(_nexusAccountSummaryLabel, enabled);
            SetLabelEnabled(_nexusDownloadSummaryLabel, enabled);
            _includeNexusPrereleaseCheckBox.Enabled = enabled;
            _nexusAdvancedToggleLink.Enabled = enabled;
            _nexusAdvancedPanel.Enabled = enabled;
            SetLabelEnabled(_nexusDomainLabel, enabled);
            _nexusDomainTextBox.Enabled = enabled;
            SetLabelEnabled(_managerNexusModIdLabel, enabled);
            _managerNexusModIdTextBox.Enabled = enabled;
        }

        private void LoadRuntimeOptions()
        {
            _runtimeOptions = _runtimeOptionsService.Load();
            RebuildRuntimeFeatureControls();
        }

        private void RebuildRuntimeFeatureControls()
        {
            for (int i = 0; i < _runtimeFeatureCheckBoxes.Count; i++)
            {
                CheckBox checkBox = _runtimeFeatureCheckBoxes[i];
                if (checkBox != null)
                {
                    _runtimeFeaturesPanel.Controls.Remove(checkBox);
                    checkBox.Dispose();
                }
            }

            _runtimeFeatureCheckBoxes.Clear();
            int optionCount = _runtimeOptions != null ? _runtimeOptions.Count : 0;
            _runtimeFeaturesEmptyLabel.Visible = optionCount == 0;

            int y = 10;
            for (int i = 0; i < optionCount; i++)
            {
                ManagerBooleanOptionRecord option = _runtimeOptions[i];
                if (option == null || string.IsNullOrEmpty(option.id))
                    continue;

                CheckBox checkBox = new ThemedCheckBox();
                checkBox.Text = BuildRuntimeOptionText(option);
                checkBox.Checked = option.value;
                checkBox.Tag = option;
                checkBox.AutoSize = false;
                checkBox.AutoEllipsis = true;
                checkBox.Size = new Size(Math.Max(260, _runtimeFeaturesPanel.Width - 24), 24);
                checkBox.Font = new Font("Segoe UI", 9.5f);
                checkBox.Location = new Point(12, y);
                checkBox.CheckedChanged += RuntimeFeatureCheckBox_CheckedChanged;
                _helpToolTip.SetToolTip(checkBox, BuildRuntimeOptionTooltip(option));
                _runtimeFeaturesPanel.Controls.Add(checkBox);
                _runtimeFeatureCheckBoxes.Add(checkBox);
                y += 28;
            }

            _runtimeFeaturesPanel.Height = optionCount == 0 ? 70 : Math.Max(54, y + 10);
            ApplyRuntimeFeatureTheme(_isDarkMode);
        }

        private static string BuildRuntimeOptionText(ManagerBooleanOptionRecord option)
        {
            string label = !string.IsNullOrEmpty(option.label) ? option.label : option.id;
            if (!string.IsNullOrEmpty(option.owner))
                label = option.owner + ": " + label;
            if (option.requiresRestart)
                label += " (restart required)";
            return label;
        }

        private static string BuildRuntimeOptionTooltip(ManagerBooleanOptionRecord option)
        {
            string tooltip = option != null ? (option.description ?? string.Empty) : string.Empty;
            if (option != null && option.requiresRestart)
            {
                if (tooltip.Length > 0)
                    tooltip += "\n\n";
                tooltip += "Restart the game for changes to take effect.";
            }
            return tooltip;
        }

        private void LoadFromSettings()
        {
            if (_settings == null)
                return;

            _suppressEvents = true;
            try
            {
                _darkModeCheckBox.Checked = _settings.DarkMode;
                _devModeCheckBox.Checked = _settings.DevMode;
                _devSettingsGroup.Visible = _settings.DevMode;
                _verboseLoggingCheckBox.Checked = string.Equals(_settings.LogLevel, "Debug", StringComparison.OrdinalIgnoreCase);
                ApplyDebugLogScopeToUi(_settings.DebugLogScope);
                _skipHarmonyCheckBox.Checked = _settings.SkipHarmonyDependencyCheck;
                _ignoreOrderCheckBox.Checked = _settings.IgnoreOrderChecks;
                _includeNexusPrereleaseCheckBox.Checked = _settings.IncludeNexusPrereleaseFiles;

                string condensePref = (_settings.AutoCondenseSaves ?? "ask").ToLowerInvariant();
                if (condensePref == "yes" || condensePref == "true") _autoCondenseCombo.SelectedIndex = 1;
                else if (condensePref == "no" || condensePref == "false") _autoCondenseCombo.SelectedIndex = 2;
                else _autoCondenseCombo.SelectedIndex = 0;

                ApplySaveBackupRetentionToUi(_settings.SaveBackupRetention);
                _enableVanillaPerfFixesCheckBox.Checked = _settings.EnableVanillaPerfFixes;
                _skipIntroLogosCheckBox.Checked = _settings.SkipIntroLogos;
                _fastLoadingTransitionsCheckBox.Checked = _settings.FastLoadingTransitions;
                _enableNexusCheckBox.Checked = _settings.EnableNexusIntegration;
                _nexusDomainTextBox.Text = _settings.NexusGameDomain ?? "sheltered";
                _managerNexusModIdTextBox.Text = _settings.ManagerNexusModId > 0 ? _settings.ManagerNexusModId.ToString() : string.Empty;
                SetNexusInputsEnabled(_enableNexusCheckBox.Checked);
                UpdateNexusStatusLabels();
                UpdateNexusOAuthControls();
                LoadRuntimeOptions();
                UpdateDynamicLayout();
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void UpdateSettingsFromUI()
        {
            if (_settings == null)
                return;

            _settings.DarkMode = _darkModeCheckBox.Checked;
            _settings.DevMode = _devModeCheckBox.Checked;
            _settings.LogLevel = _verboseLoggingCheckBox.Checked ? "Debug" : "Info";
            _settings.DebugLogScope = ReadDebugLogScopeFromUi();
            _settings.SkipHarmonyDependencyCheck = _skipHarmonyCheckBox.Checked;
            _settings.IgnoreOrderChecks = _ignoreOrderCheckBox.Checked;
            _settings.IncludeNexusPrereleaseFiles = _includeNexusPrereleaseCheckBox.Checked;

            string choice = "ask";
            if (_autoCondenseCombo.SelectedIndex == 1) choice = "yes";
            else if (_autoCondenseCombo.SelectedIndex == 2) choice = "no";
            _settings.AutoCondenseSaves = choice;
            _settings.SaveBackupRetention = ReadSaveBackupRetentionFromUi();

            UpdatePerformanceSettingsFromUI();
            _settings.EnableNexusIntegration = _enableNexusCheckBox.Checked;
            _settings.NexusGameDomain = (_nexusDomainTextBox.Text ?? string.Empty).Trim().ToLowerInvariant();
            int managerModId;
            if (int.TryParse((_managerNexusModIdTextBox.Text ?? string.Empty).Trim(), out managerModId) && managerModId >= 0)
                _settings.ManagerNexusModId = managerModId;
            else
                _settings.ManagerNexusModId = 0;
        }

        private void PerformanceCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            UpdatePerformanceSettingsFromUI();
            TriggerSave();
        }

        private void UpdatePerformanceSettingsFromUI()
        {
            _settings.EnableVanillaPerfFixes = _enableVanillaPerfFixesCheckBox.Checked;
            _settings.SkipIntroLogos = _skipIntroLogosCheckBox.Checked;
            _settings.FastLoadingTransitions = _fastLoadingTransitionsCheckBox.Checked;
        }

        private void ApplySaveBackupRetentionToUi(int retention)
        {
            bool previousSuppress = _suppressEvents;
            _suppressEvents = true;
            try
            {
                if (retention == AppSettings.SaveBackupRetentionDisabled)
                {
                    _saveBackupRetentionCombo.SelectedIndex = 1;
                }
                else if (retention < 0)
                {
                    _saveBackupRetentionCombo.SelectedIndex = 2;
                }
                else
                {
                    _saveBackupRetentionCombo.SelectedIndex = 0;
                    _saveBackupRetentionCountNumeric.Value = Math.Max(
                        _saveBackupRetentionCountNumeric.Minimum,
                        Math.Min(_saveBackupRetentionCountNumeric.Maximum, retention));
                }

                UpdateSaveBackupRetentionInputs();
            }
            finally
            {
                _suppressEvents = previousSuppress;
            }
        }

        private int ReadSaveBackupRetentionFromUi()
        {
            if (_saveBackupRetentionCombo.SelectedIndex == 1)
                return AppSettings.SaveBackupRetentionDisabled;
            if (_saveBackupRetentionCombo.SelectedIndex == 2)
                return AppSettings.SaveBackupRetentionAlways;
            return (int)_saveBackupRetentionCountNumeric.Value;
        }

        private void ApplyDebugLogScopeToUi(string scope)
        {
            string normalized = AppSettings.NormalizeDebugLogScope(scope);
            _debugLogScopeCombo.SelectedIndex = normalized == AppSettings.DebugLogScopeAll ? 1 : 0;
            UpdateDebugLogScopeInputs();
        }

        private string ReadDebugLogScopeFromUi()
        {
            return _debugLogScopeCombo.SelectedIndex == 1
                ? AppSettings.DebugLogScopeAll
                : AppSettings.DebugLogScopeMod;
        }

        private void UpdateSaveBackupRetentionInputs()
        {
            bool limited = _saveBackupRetentionCombo.SelectedIndex == 0;
            SetLabelEnabled(_saveBackupRetentionCountLabel, limited);
            _saveBackupRetentionCountNumeric.Enabled = limited;
        }

        private void UpdateDebugLogScopeInputs()
        {
            bool enabled = _verboseLoggingCheckBox.Checked;
            SetLabelEnabled(_debugLogScopeLabel, enabled);
            _debugLogScopeCombo.Enabled = enabled;
        }

        private void UpdateNexusStatusLabels()
        {
            if (_nexusAccountStatus == null)
            {
                _nexusAccountSummaryLabel.Text = "Nexus account: not checked yet.";
                _nexusDownloadSummaryLabel.Text = "Browse mods and check for updates without signing in. Sign in to install mods from Nexus. Nexus may ask you to approve individual downloads.";
                return;
            }

            string summary = _nexusAccountStatus.Summary;
            if (!string.IsNullOrEmpty(_nexusAccountStatus.DownloadPreference) || !string.IsNullOrEmpty(_nexusAccountStatus.DownloadLocation))
            {
                summary += " Preference: " +
                    (!string.IsNullOrEmpty(_nexusAccountStatus.DownloadPreference) ? _nexusAccountStatus.DownloadPreference : "unknown") +
                    (!string.IsNullOrEmpty(_nexusAccountStatus.DownloadLocation) ? (" via " + _nexusAccountStatus.DownloadLocation) : string.Empty) +
                    ".";
            }

            _nexusAccountSummaryLabel.Text = "Nexus account: " + summary;

            string detail = _nexusAccountStatus.DirectDownloadSummary;
            if (!string.IsNullOrEmpty(_nexusAccountStatus.ErrorMessage))
                detail += " Details: " + _nexusAccountStatus.ErrorMessage;
            _nexusDownloadSummaryLabel.Text = detail;
        }

        private void UpdateNexusOAuthControls()
        {
            if (_nexusOAuthSignInButton == null)
                return;

            bool enabled = _settings == null || _settings.EnableNexusIntegration;
            bool oauth = _nexusOAuthRegistrationAvailable;
            bool hasSession = _settings != null && _settings.HasNexusOAuthSession;
            _nexusApiKeyTextBox.Visible = !oauth;
            _nexusApiKeyPageLink.Visible = !oauth;
            _nexusApiKeyTextBox.Enabled = enabled && !_nexusApiKeyBusy;
            _nexusOAuthSignInButton.Text = oauth ? "Sign in to Nexus" : (_nexusApiKeyBusy ? "Checking key..." : "Save API key");
            _nexusOAuthSignOutButton.Text = oauth ? "Sign out" : "Clear key";
            _nexusOAuthSignInButton.Enabled = enabled && (oauth
                ? !hasSession
                : !_nexusApiKeyBusy && !string.IsNullOrEmpty(_nexusApiKeyTextBox.Text.Trim()));
            _nexusOAuthSignOutButton.Enabled = oauth ? enabled && hasSession : _nexusApiKeyStored && !_nexusApiKeyBusy;
            _helpToolTip.SetToolTip(_nexusOAuthSignInButton, oauth
                ? "Sign in securely through Nexus in your browser."
                : "Check your personal API key with Nexus and save it on this PC.");
            _nexusOAuthStatusLabel.Visible = oauth;
            _nexusOAuthStatusLabel.Text = hasSession
                ? "Signed in securely on this PC."
                : "Sign in opens Nexus in your browser.";
        }

        private void DarkModeCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _isDarkMode = _darkModeCheckBox.Checked;
            _settings.DarkMode = _isDarkMode;
            if (DarkModeChanged != null)
                DarkModeChanged(_isDarkMode);
            TriggerSave();
        }

        private void DevModeCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.DevMode = _devModeCheckBox.Checked;
            UpdateDynamicLayout();
            TriggerSave();
        }

        private void VerboseLoggingCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.LogLevel = _verboseLoggingCheckBox.Checked ? "Debug" : "Info";
            _settings.DebugLogScope = ReadDebugLogScopeFromUi();
            UpdateDebugLogScopeInputs();
            TriggerSave();
        }

        private void DebugLogScopeCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.DebugLogScope = ReadDebugLogScopeFromUi();
            TriggerSave();
        }

        private void SkipHarmonyCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.SkipHarmonyDependencyCheck = _skipHarmonyCheckBox.Checked;
            TriggerSave();
        }

        private void IgnoreOrderCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.IgnoreOrderChecks = _ignoreOrderCheckBox.Checked;
            TriggerSave();
        }

        private void IncludeNexusPrereleaseCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.IncludeNexusPrereleaseFiles = _includeNexusPrereleaseCheckBox.Checked;
            TriggerSave();
        }

        private void AutoCondenseCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            string choice = "ask";
            if (_autoCondenseCombo.SelectedIndex == 1) choice = "yes";
            else if (_autoCondenseCombo.SelectedIndex == 2) choice = "no";
            _settings.AutoCondenseSaves = choice;
            TriggerSave();
        }

        private void SaveBackupRetentionCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateSaveBackupRetentionInputs();
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.SaveBackupRetention = ReadSaveBackupRetentionFromUi();
            TriggerSave();
        }

        private void SaveBackupRetentionCountNumeric_ValueChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.SaveBackupRetention = ReadSaveBackupRetentionFromUi();
            TriggerSave();
        }

        private void EnableNexusCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            _settings.EnableNexusIntegration = _enableNexusCheckBox.Checked;
            SetNexusInputsEnabled(_enableNexusCheckBox.Checked);
            TriggerSave();
        }

        private void NexusOAuthSignInButton_Click(object sender, EventArgs e)
        {
            if (!_nexusOAuthRegistrationAvailable)
            {
                string key = _nexusApiKeyTextBox.Text;
                _nexusApiKeyTextBox.Clear();
                if (NexusApiKeySubmitted != null)
                    NexusApiKeySubmitted(key);
            }
            else if (NexusOAuthSignInRequested != null)
                NexusOAuthSignInRequested();
        }

        private void NexusOAuthSignOutButton_Click(object sender, EventArgs e)
        {
            bool hasCredential = _nexusOAuthRegistrationAvailable
                ? _settings != null && _settings.HasNexusOAuthSession
                : _nexusApiKeyStored;
            if (!hasCredential)
                return;

            if (!ManagerDialog.Confirm(this, "Sign out of Nexus?", "You can still browse mods and check for updates.",
                "Sign out", ActionButtonKind.Secondary))
            {
                return;
            }

            if (NexusOAuthSignOutRequested != null)
                NexusOAuthSignOutRequested();
        }

        private void NexusDomainTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;
            _settings.NexusGameDomain = (_nexusDomainTextBox.Text ?? string.Empty).Trim().ToLowerInvariant();
            TriggerSave();
        }

        private void ManagerNexusModIdTextBox_TextChanged(object sender, EventArgs e)
        {
            if (ShouldIgnoreSettingsEvent())
                return;

            string raw = (_managerNexusModIdTextBox.Text ?? string.Empty).Trim();
            if (raw.Length == 0)
            {
                _settings.ManagerNexusModId = 0;
                TriggerSave();
                return;
            }

            int parsed;
            if (int.TryParse(raw, out parsed) && parsed >= 0)
            {
                _settings.ManagerNexusModId = parsed;
                TriggerSave();
            }
        }

        private void NexusAdvancedToggleLink_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            _showAdvancedNexusOptions = !_showAdvancedNexusOptions;
            _nexusAdvancedToggleLink.Text = _showAdvancedNexusOptions ? "Hide advanced Nexus options" : "Show advanced Nexus options";
            UpdateDynamicLayout();
        }

        private void RuntimeFeaturesRefreshButton_Click(object sender, EventArgs e)
        {
            using (ManagerTiming.Action("Refresh runtime features"))
            {
                LoadRuntimeOptions();
                UpdateDynamicLayout();
            }
        }

        private void RuntimeFeatureCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (_suppressEvents)
                return;

            CheckBox checkBox = sender as CheckBox;
            ManagerBooleanOptionRecord option = checkBox != null ? checkBox.Tag as ManagerBooleanOptionRecord : null;
            if (option == null || string.IsNullOrEmpty(option.id))
                return;

            option.value = checkBox.Checked;
            _runtimeOptionsService.SetBool(option.id, option.value);
        }

        private void ResetButton_Click(object sender, EventArgs e)
        {
            if (!ManagerDialog.Confirm(this, "Reset Manager settings?",
                "Restore the default settings for the Manager.",
                "Reset settings", ActionButtonKind.Danger))
                return;

            ResetSettings();
        }

        private void ResetSettings()
        {
            _settings = new AppSettings();
            _nexusAccountStatus = null;
            LoadFromSettings();
            if (SettingsChanged != null)
                SettingsChanged(_settings);
        }

        private void ResetWindowButton_Click(object sender, EventArgs e)
        {
            if (!ManagerDialog.Confirm(this, "Reset window layout?",
                "Restore the default size and position of the Manager window.",
                "Reset layout", ActionButtonKind.Secondary))
                return;
            if (ResetWindowRequested != null)
                ResetWindowRequested();
        }

    }
}
