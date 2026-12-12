using System;
using System.Drawing;
using System.Windows.Forms;

namespace Manager.Views
{
    public partial class SettingsTab
    {
        private static class SettingsTabLayout
        {
            public const int MinContentWidth = 640;
            public const int Margin = 20;
            public const int SectionGap = 24;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateDynamicLayout();
        }

        private void UpdateDynamicLayout()
        {
            if (_contentPanel == null || _initializingView)
                return;

            Point scrollPosition = _scrollPanel != null ? _scrollPanel.AutoScrollPosition : Point.Empty;

            if (_scrollPanel != null)
                _scrollPanel.SuspendLayout();
            _contentPanel.SuspendLayout();

            try
            {
                int contentWidth = GetContentWidth();
                int x = SettingsTabLayout.Margin;
                int y = SettingsTabLayout.Margin;

                _contentPanel.Width = contentWidth;

                y = LayoutAppearanceSection(x, y);
                y = LayoutSavesSection(x, y);
                y = LayoutPerformanceSection(x, y);
                y = LayoutNexusSection(x, y, contentWidth);
                y = LayoutRuntimeFeaturesSection(x, y, contentWidth);
                y = LayoutDeveloperSection(x, y);
                y = LayoutActionButtons(x, y, contentWidth);

                int contentHeight = y + SettingsTabLayout.Margin;
                _contentPanel.Size = new Size(contentWidth, contentHeight);

                if (_scrollPanel != null)
                {
                    _scrollPanel.AutoScrollMinSize = new Size(contentWidth, contentHeight);
                    _scrollPanel.AutoScrollPosition = new Point(-scrollPosition.X, -scrollPosition.Y);
                }
            }
            finally
            {
                _contentPanel.ResumeLayout(false);
                if (_scrollPanel != null)
                    _scrollPanel.ResumeLayout(false);
            }
        }

        private int GetContentWidth()
        {
            if (_scrollPanel == null)
                return SettingsTabLayout.MinContentWidth;

            int scrollbarReserve = SystemInformation.VerticalScrollBarWidth + 8;
            int viewportWidth = _scrollPanel.ClientSize.Width - scrollbarReserve;
            return Math.Max(SettingsTabLayout.MinContentWidth, viewportWidth);
        }

        // 1. Appearance - manager look only.
        private int LayoutAppearanceSection(int x, int y)
        {
            y = Place(_themeLabel, x, y, 12);
            return Place(_darkModeCheckBox, x + 10, y, SettingsTabLayout.SectionGap);
        }

        // 2. Saves - slot organization then backup retention.
        private int LayoutSavesSection(int x, int y)
        {
            y = Place(_savesLabel, x, y, 12);
            x += 10;
            y = Place(_autoCondenseLabel, x, y, 6);
            y = Place(_autoCondenseCombo, x, y, 14);
            y = Place(_saveBackupRetentionLabel, x, y, 6);
            _saveBackupRetentionCombo.Width = _autoCondenseCombo.Width;
            Place(_saveBackupRetentionCombo, x, y, 0);
            Place(_saveBackupRetentionCountLabel, _saveBackupRetentionCombo.Right + 18,
                y + Math.Max(0, (_saveBackupRetentionCombo.Height - _saveBackupRetentionCountLabel.Height) / 2), 0);
            Place(_saveBackupRetentionCountNumeric, _saveBackupRetentionCountLabel.Left + _saveBackupRetentionCountLabel.PreferredWidth + 8, y, 0);

            y = Math.Max(_saveBackupRetentionCombo.Bottom, _saveBackupRetentionCountNumeric.Bottom) + 12;
            y = Place(_restoreFirstRunButton, x, y, 8);
            if (_hasImportedFolders)
                y = Place(_tidyOldInstallButton, x, y, 8);
            return y + 12;
        }

        private int LayoutPerformanceSection(int x, int y)
        {
            y = Place(_performanceLabel, x, y, 12);
            int inset = x + 10;
            y = Place(_enableVanillaPerfFixesCheckBox, inset, y, 8);
            y = Place(_skipIntroLogosCheckBox, inset, y, 8);
            return Place(_fastLoadingTransitionsCheckBox, inset, y, SettingsTabLayout.SectionGap);
        }

        private int LayoutNexusSection(int x, int y, int contentWidth)
        {
            int usableWidth = GetUsableWidth(contentWidth);
            int summaryWidth = Math.Max(320, usableWidth - 10);

            int inset = x + 10;
            y = Place(_nexusLabel, x, y, 12);
            y = Place(_enableNexusCheckBox, inset, y, 10);

            if (!_nexusOAuthRegistrationAvailable)
            {
                y = Place(_nexusApiKeyPageLink, inset, y, 6);
                y = Place(_nexusApiKeyTextBox, inset, y, 8);
            }

            PlaceButton(_nexusOAuthSignInButton, inset, y);
            PlaceButton(_nexusOAuthSignOutButton, _nexusOAuthSignInButton.Right + 10, y);
            y = Math.Max(_nexusOAuthSignInButton.Bottom, _nexusOAuthSignOutButton.Bottom) + 8;

            if (_nexusOAuthRegistrationAvailable)
                y = PlaceSummary(_nexusOAuthStatusLabel, inset, y, summaryWidth);

            y = PlaceSummary(_nexusAccountSummaryLabel, inset, y, summaryWidth);
            y = PlaceSummary(_nexusDownloadSummaryLabel, inset, y, summaryWidth);
            y = Place(_includeNexusPrereleaseCheckBox, inset, y, 12);

            // Game domain and manager mod ID are for developers only.
            bool developer = _devModeCheckBox.Checked;
            _nexusAdvancedToggleLink.Visible = developer;
            if (developer)
            {
                y = Place(_nexusAdvancedToggleLink, inset, y, 8);
            }

            _nexusAdvancedPanel.Location = new Point(x + 10, y);
            bool showAdvanced = developer && _showAdvancedNexusOptions;
            _nexusAdvancedPanel.Visible = showAdvanced;
            if (showAdvanced)
                y += _nexusAdvancedPanel.Height + 14;
            else
                y += 6;

            _separator.Location = new Point(x, y);
            _separator.Width = usableWidth;

            return y + SettingsTabLayout.SectionGap;
        }

        private int LayoutRuntimeFeaturesSection(int x, int y, int contentWidth)
        {
            // Runtime feature switches (log suppression, experimental editors) are
            // developer tools.
            bool show = _devModeCheckBox.Checked;
            _runtimeFeaturesLabel.Visible = show;
            _runtimeFeaturesRefreshButton.Visible = show;
            _runtimeFeaturesPanel.Visible = show;
            if (!show)
                return y;

            int panelWidth = GetUsableWidth(contentWidth);

            Place(_runtimeFeaturesLabel, x, y, 0);
            _runtimeFeaturesRefreshButton.Size = _runtimeFeaturesRefreshButton.GetPreferredSize(Size.Empty);
            Place(_runtimeFeaturesRefreshButton, x + panelWidth - _runtimeFeaturesRefreshButton.Width, y, 0);
            y = Math.Max(_runtimeFeaturesLabel.Bottom, _runtimeFeaturesRefreshButton.Bottom) + 6;

            _runtimeFeaturesPanel.Location = new Point(x, y);
            _runtimeFeaturesPanel.Width = panelWidth;

            _runtimeFeaturesEmptyLabel.Width = Math.Max(260, panelWidth - 24);
            UpdateRuntimeFeatureControlWidths(panelWidth);

            return y + _runtimeFeaturesPanel.Height + SettingsTabLayout.SectionGap;
        }

        private int LayoutDeveloperSection(int x, int y)
        {
            y = Place(_devModeCheckBox, x, y, 12);

            _devSettingsGroup.Location = new Point(x, y);
            // Test the setting, not Visible: Visible reads false while the tab is hidden.
            _devSettingsGroup.Visible = _devModeCheckBox.Checked;
            if (_devModeCheckBox.Checked)
                y += _devSettingsGroup.Height + 15;

            return y;
        }

        private int LayoutActionButtons(int x, int y, int contentWidth)
        {
            PlaceButton(_resetButton, x, y);
            _resetWindowButton.Size = _resetWindowButton.GetPreferredSize(Size.Empty);
            if (_resetButton.Right + 10 + _resetWindowButton.Width > contentWidth - x)
                Place(_resetWindowButton, x, _resetButton.Bottom + 8, 0);
            else
                Place(_resetWindowButton, _resetButton.Right + 10, y, 0);
            return Math.Max(_resetButton.Bottom, _resetWindowButton.Bottom);
        }

        private int GetUsableWidth(int contentWidth)
        {
            return Math.Max(300, contentWidth - (SettingsTabLayout.Margin * 2));
        }

        private static int Place(Control control, int x, int y, int gap)
        {
            control.Location = new Point(x, y);
            return control.Bottom + gap;
        }

        private static void PlaceButton(Button button, int x, int y)
        {
            button.Size = button.GetPreferredSize(Size.Empty);
            Place(button, x, y, 0);
        }

        private static int PlaceSummary(Label label, int x, int y, int width)
        {
            int height = TextRenderer.MeasureText(label.Text, label.Font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            label.Size = new Size(width, Math.Max(label.Font.Height, height));
            return Place(label, x, y, 6);
        }

        private void UpdateRuntimeFeatureControlWidths(int panelWidth)
        {
            int checkBoxWidth = Math.Max(260, panelWidth - 24);
            for (int i = 0; i < _runtimeFeatureCheckBoxes.Count; i++)
            {
                CheckBox checkBox = _runtimeFeatureCheckBoxes[i];
                if (checkBox != null)
                    checkBox.Width = checkBoxWidth;
            }
        }
    }
}
