namespace ProjectLivingRoom;

internal sealed class MainForm : Form
{
    private readonly Label selection = new() { AutoSize = true, Padding = new(4, 1, 4, 1) };
    private readonly Label arcadeWarning = new()
    {
        AutoSize = true, Padding = new(4, 2, 4, 2), ForeColor = Color.DarkRed, Visible = false
    };
    private readonly ComboBox coreSelector = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(CoreProfile.Name),
        Width = 200, AccessibleName = "Emulator"
    };
    private readonly FlowLayoutPanel coreSelectorRow = new()
    {
        Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Visible = false
    };
    private readonly TableLayoutPanel foreground = new()
    {
        Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new(12),
        BackColor = Color.White, Visible = false
    };
    private readonly TableLayoutPanel emptyState = new()
    {
        Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Color.Transparent
    };
    private readonly Panel settingsViewport = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.Transparent };
    private readonly TableLayoutPanel settings = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 2, Padding = new(0, 4, 12, 8), BackColor = Color.Transparent
    };
    private readonly TextBox destination = new() { Dock = DockStyle.Fill, AccessibleName = "Export executable path" };
    private readonly Button browse = new() { Text = "Browse…", AutoSize = true, Enabled = false };
    private readonly Button export = new() { Text = "Create EXE", AutoSize = true, Enabled = false };
    private readonly TableLayoutPanel biosPanel = new()
    {
        Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 2, Visible = false,
        BackColor = Color.Transparent
    };
    private readonly Label biosLabel = new() { AutoSize = true, Padding = new(4, 1, 4, 1) };
    private readonly TextBox biosPath = new() { Dock = DockStyle.Fill, ReadOnly = true, AccessibleName = "Optional BIOS file" };
    private readonly Button browseBios = new() { Text = "Browse BIOS…", AutoSize = true };
    private readonly Button clearBios = new() { Text = "Remove", AutoSize = true, Enabled = false };
    private readonly TableLayoutPanel iconPanel = new()
    {
        Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1
    };
    private readonly TextBox iconPath = new() { Dock = DockStyle.Fill, ReadOnly = true, AccessibleName = "Optional icon image" };
    private readonly Button browseIcon = new() { Text = "Browse Icon…", AutoSize = true };
    private readonly Button clearIcon = new() { Text = "Remove", AutoSize = true, Enabled = false };
    private readonly ToolStripMenuItem open = new("Open ROM…") { ShortcutKeys = Keys.Control | Keys.O };
    private readonly ToolStripMenuItem openArcade = new("Open Arcade ROM Set…");
    private CancellationTokenSource? arcadeAudit;
    private bool arcadeVerified;
    private readonly Dictionary<string, Control> editors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionSelections> rememberedSelections = new(StringComparer.Ordinal);
    private readonly Icon appIcon;
    private readonly Bitmap? wallTexture;
    private readonly Font startupFont;
    private string? lastRomFolder;
    private RomSource? rom;
    private byte[] romHeader = [];
    private CoreProfile? core;
    private BiosProfile? biosProfile;
    private SessionSelections? currentSelections;
    private GameIcon? gameIcon;

    internal MainForm()
    {
        Text = "Project Living Room";
        using var iconResource = typeof(MainForm).Assembly.GetManifestResourceStream("ProjectLivingRoom.RCA.ico")!;
        appIcon = new Icon(iconResource);
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new(590, 400);
        Size = new(760, 650);
        AutoScaleMode = AutoScaleMode.Dpi;

        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("File");
        file.DropDownItems.Add(open);
        file.DropDownItems.Add(openArcade);
        openArcade.Click += (_, _) => OpenArcadeSet();
        menu.Items.Add(file);
        menu.Items.Add(InjectorHelp.CreateMenu(this));
        MainMenuStrip = menu;
        open.Click += (_, _) => OpenRom();

        wallTexture = LoadWallTexture();
        var wall = new Panel
        {
            Dock = DockStyle.Fill, Padding = new(0, 24, 0, 24),
            BackgroundImage = wallTexture, BackgroundImageLayout = ImageLayout.Tile
        };
        startupFont = new Font(Font.FontFamily, 13f, FontStyle.Bold);
        emptyState.ColumnStyles.Add(new(SizeType.Percent, 100));
        emptyState.RowStyles.Add(new(SizeType.Percent, 100));
        emptyState.Controls.Add(new Label
        {
            Text = "Open a ROM from the File menu.", AutoSize = true, Anchor = AnchorStyles.None,
            Font = startupFont, BackColor = Color.White, Padding = new(14, 8, 14, 8)
        }, 0, 0);
        foreground.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreground.RowStyles.Add(new(SizeType.AutoSize));
        foreground.RowStyles.Add(new(SizeType.Percent, 100));
        foreground.RowStyles.Add(new(SizeType.AutoSize));
        foreground.RowStyles.Add(new(SizeType.AutoSize));
        foreground.RowStyles.Add(new(SizeType.AutoSize));
        foreground.RowStyles.Add(new(SizeType.AutoSize));
        settings.ColumnStyles.Add(new(SizeType.Percent, 48));
        settings.ColumnStyles.Add(new(SizeType.Percent, 52));
        settingsViewport.Controls.Add(settings);

        var output = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, BackColor = Color.Transparent
        };
        output.ColumnStyles.Add(new(SizeType.Percent, 100));
        output.ColumnStyles.Add(new(SizeType.AutoSize));
        output.ColumnStyles.Add(new(SizeType.AutoSize));
        output.Controls.Add(destination, 0, 0);
        output.Controls.Add(browse, 1, 0);
        output.Controls.Add(export, 2, 0);
        biosPanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        biosPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        biosPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        biosPanel.Controls.Add(biosLabel, 0, 0);
        biosPanel.SetColumnSpan(biosLabel, 3);
        biosPanel.Controls.Add(biosPath, 0, 1);
        biosPanel.Controls.Add(browseBios, 1, 1);
        biosPanel.Controls.Add(clearBios, 2, 1);
        iconPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        iconPanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        iconPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        iconPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        iconPanel.Controls.Add(new Label { Text = "Icon (optional)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        iconPanel.Controls.Add(iconPath, 1, 0);
        iconPanel.Controls.Add(browseIcon, 2, 0);
        iconPanel.Controls.Add(clearIcon, 3, 0);
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        header.Controls.Add(selection, 0, 0);
        coreSelectorRow.Controls.Add(new Label { Text = "Emulator", AutoSize = true, Anchor = AnchorStyles.Left });
        coreSelectorRow.Controls.Add(coreSelector);
        header.Controls.Add(coreSelectorRow, 0, 1);
        header.Controls.Add(arcadeWarning, 0, 2);
        header.SizeChanged += (_, _) => arcadeWarning.MaximumSize = new Size(Math.Max(header.Width - 12, 1), 0);
        foreground.Controls.Add(header, 0, 0);
        foreground.Controls.Add(settingsViewport, 0, 1);
        foreground.Controls.Add(biosPanel, 0, 2);
        foreground.Controls.Add(iconPanel, 0, 3);
        foreground.Controls.Add(new Label
        {
            AutoSize = true, Padding = new(4, 1, 4, 1), Text = "Save executable to"
        }, 0, 4);
        foreground.Controls.Add(output, 0, 5);
        wall.Controls.Add(foreground);
        wall.Controls.Add(emptyState);
        Controls.Add(wall);
        Controls.Add(menu);

        coreSelector.SelectedIndexChanged += (_, _) => ChangeCore();
        browse.Click += (_, _) => BrowseDestination();
        browseBios.Click += (_, _) => BrowseBios();
        clearBios.Click += (_, _) => SetBiosSelection(null);
        biosPath.TextChanged += (_, _) => clearBios.Enabled = biosPath.TextLength > 0;
        browseIcon.Click += (_, _) => BrowseIcon();
        clearIcon.Click += (_, _) => ResetIcon();
        destination.TextChanged += (_, _) => UpdateExport();
        export.Click += async (_, _) => await ExportAsync();
    }

    private static Bitmap? LoadWallTexture()
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("ProjectLivingRoom.Wall.wood-wall.jpg");
        if (stream is null)
            return null;

        try
        {
            using var original = Image.FromStream(stream);
            return new Bitmap(original);
        }
        catch (Exception error) when (error is IOException or ArgumentException
            or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            arcadeAudit?.Cancel();
            appIcon.Dispose();
            wallTexture?.Dispose();
            startupFont.Dispose();
        }
    }

    private void OpenRom()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open ROM",
            Filter = CoreProfile.RomFilter,
            InitialDirectory = lastRomFolder ?? string.Empty,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        lastRomFolder = Path.GetDirectoryName(dialog.FileName);
        LoadRom(dialog.FileName);
    }

    private void OpenArcadeSet()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open Arcade ROM Set",
            Filter = "MAME ROM-set ZIP (*.zip)|*.zip",
            InitialDirectory = lastRomFolder ?? string.Empty,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        lastRomFolder = Path.GetDirectoryName(dialog.FileName);
        try
        {
            if (!RomSource.IsZip(dialog.FileName))
                throw new InvalidDataException("Choose a MAME ROM-set ZIP.");

            LoadSource(RomSource.FromFile(dialog.FileName), CoreProfile.ArcadeCores);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or NotSupportedException or ArgumentException)
        {
            ShowError($"Could not open {Path.GetFileName(dialog.FileName)}.\n\n{error.Message}");
        }
    }

    private void LoadRom(string fileName)
    {
        try
        {
            var selected = RomSource.IsZip(fileName) ? SelectArchiveRom(fileName) : RomSource.FromFile(fileName);
            if (selected is null)
                return;

            var matches = CoreProfile.ForPath(selected.FileName);
            if (matches.Length == 0)
            {
                MessageBox.Show(this, "No emulator available for this type of file", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            LoadSource(selected, matches);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or NotSupportedException or ArgumentException)
        {
            ShowError($"Could not open {Path.GetFileName(fileName)}.\n\n{error.Message}");
        }
    }

    private void LoadSource(RomSource selected, CoreProfile[] matches)
    {
        var selectedCore = matches[0];
        var coreSettings = selectedCore.ReadSettings().ToArray();
        var header = selected.IsArcadeSet ? [] : selected.ReadHeader(BiosProfile.RomHeaderSize);
        var outputPath = selected.DefaultOutputPath;

        RememberSettings();
        ClearSelection();
        rom = selected;
        romHeader = header;
        ApplyCore(selectedCore, coreSettings, selected);
        coreSelector.Items.AddRange(matches);
        coreSelector.SelectedItem = selectedCore;
        coreSelectorRow.Visible = matches.Length > 1;
        browse.Enabled = true;
        destination.Text = outputPath;
        emptyState.Hide();
        foreground.Show();
        UpdateExport();
        if (selected.IsArcadeSet)
            _ = CheckArcadeSetAsync(selected, selectedCore);
    }

    private async Task CheckArcadeSetAsync(RomSource source, CoreProfile revision)
    {
        arcadeAudit?.Cancel();
        using var request = new CancellationTokenSource();
        arcadeAudit = request;
        arcadeVerified = false;
        arcadeWarning.Show();
        arcadeWarning.ForeColor = SystemColors.ControlText;
        arcadeWarning.Text = $"Checking the full non-merged ZIP against {revision.Name}…";
        UpdateExport();

        string? problem;
        try
        {
            problem = await Task.Run(() => ArcadeAudit.Verify(source, revision, request.Token), request.Token);
            if (problem is null && (!File.Exists(revision.ArcadeCorePath)
                || !File.Exists(revision.PlayerPath) || !File.Exists(revision.LicensePath)))
                problem = $"The set matches {revision.Name}, but its player files are missing. Reinstall the injector.";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or NotSupportedException or System.Xml.XmlException or InvalidOperationException)
        {
            problem = $"Could not verify {revision.Name}. {error.Message}";
        }
        finally
        {
            if (ReferenceEquals(arcadeAudit, request))
                arcadeAudit = null;
        }

        if (request.IsCancellationRequested || IsDisposed)
            return;

        arcadeVerified = problem is null;
        arcadeWarning.Text = problem ?? $"Full non-merged ZIP verified for {revision.Name}.";
        arcadeWarning.ForeColor = problem is null ? SystemColors.ControlText : Color.DarkRed;
        UpdateExport();
    }

    private RomSource? SelectArchiveRom(string archivePath)
    {
        var candidates = RomSource.FindInZip(archivePath);
        if (candidates.Length == 0)
            throw new InvalidDataException("The ZIP archive contains no supported cartridge ROMs up to 32 MiB.");
        if (candidates.Length == 1)
            return candidates[0];

        using var dialog = new Form
        {
            Text = $"Choose a ROM from {Path.GetFileName(archivePath)}",
            Icon = Icon, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(620, 360), MinimumSize = new Size(380, 240),
            MinimizeBox = false, AutoScaleMode = AutoScaleMode.Dpi
        };
        var list = new ListBox { AccessibleName = "ROMs in ZIP archive", Dock = DockStyle.Fill,
            HorizontalScrollbar = true, IntegralHeight = false, FormattingEnabled = true };
        // Display the full entry path so cartridges in different folders can be distinguished.
        list.Format += (_, args) =>
        {
            if (args.ListItem is RomSource candidate)
                args.Value = candidate.EntryName;
        };
        list.Items.AddRange(candidates);
        list.SelectedIndex = 0;

        var openRom = new Button { Text = "Open ROM", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true, Padding = new Padding(6) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(openRom);
        dialog.Controls.Add(list);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = openRom;
        dialog.CancelButton = cancel;
        list.DoubleClick += (_, _) => { if (list.SelectedItem is not null) dialog.DialogResult = DialogResult.OK; };
        return dialog.ShowDialog(this) == DialogResult.OK ? list.SelectedItem as RomSource : null;
    }

    private void ChangeCore()
    {
        if (rom is not RomSource selectedRom || core is null
            || coreSelector.SelectedItem is not CoreProfile selectedCore || selectedCore == core)
            return;

        Setting[] coreSettings;
        try
        {
            coreSettings = selectedCore.ReadSettings().ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            coreSelector.SelectedItem = core;
            ShowError($"Could not load the {selectedCore.Name} settings.\n\n{error.Message}");
            return;
        }

        RememberSettings();
        ApplyCore(selectedCore, coreSettings, selectedRom);
        if (selectedRom.IsArcadeSet)
            _ = CheckArcadeSetAsync(selectedRom, selectedCore);
    }

    private void ApplyCore(CoreProfile selectedCore, Setting[] coreSettings, RomSource selectedRom)
    {
        core = selectedCore;
        if (!rememberedSelections.TryGetValue(core.Id, out currentSelections))
        {
            currentSelections = new SessionSelections();
            rememberedSelections.Add(core.Id, currentSelections);
        }
        selection.Text = $"{selectedRom.DisplayName} — {core.Name}";
        settings.SuspendLayout();
        ClearSettings();
        AddSetting(new("player.title", "Window title", selectedRom.Title, []));
        AddSetting(new("player.display", "Display mode", "Windowed", ["Windowed", "Fullscreen"]));
        AddSetting(new("player.scale", "Window scale", "3×", ["1×", "2×", "3×", "4×"]));
        foreach (var option in coreSettings)
            AddSetting(option);
        settings.ResumeLayout();
        RefreshBiosProfile();
    }

    private void RememberSettings()
    {
        if (currentSelections is null)
            return;

        currentSelections.Settings.Clear();
        string? defaultTitle = rom?.Title;
        foreach (var (key, editor) in editors)
        {
            if (key != "player.title" || editor.Text != defaultTitle)
                currentSelections.Settings.Add(key, editor.Text);
        }
    }

    private void ClearSelection()
    {
        core = null;
        arcadeAudit?.Cancel();
        arcadeAudit = null;
        arcadeVerified = false;
        arcadeWarning.Hide();
        coreSelector.Items.Clear();
        coreSelectorRow.Hide();
        rom = null;
        romHeader = [];
        currentSelections = null;
        foreground.Hide();
        emptyState.Show();
        RefreshBiosProfile();
        destination.Clear();
        ResetIcon();
        browse.Enabled = false;
        ClearSettings();
        UpdateExport();
    }

    private void ClearSettings()
    {
        settingsViewport.AutoScrollPosition = Point.Empty;
        while (settings.Controls.Count > 0)
            settings.Controls[0].Dispose();
        settings.RowStyles.Clear();
        settings.RowCount = 0;
        editors.Clear();
    }

    private void AddSetting(Setting setting)
    {
        string? remembered = currentSelections?.Settings.GetValueOrDefault(setting.Key);
        Control editor;
        if (setting.Choices.Length == 0)
        {
            editor = new TextBox { Text = remembered ?? setting.Default };
        }
        else
        {
            var list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            list.Items.AddRange(setting.Choices);
            list.SelectedItem = remembered ?? setting.Default;
            if (list.SelectedIndex < 0)
                list.SelectedItem = setting.Default;
            if (list.SelectedIndex < 0)
                list.SelectedIndex = 0;
            editor = list;
        }
        editor.AccessibleName = setting.Label;
        editor.Dock = DockStyle.Top;
        var row = settings.RowCount++;
        settings.RowStyles.Add(new(SizeType.AutoSize));
        settings.Controls.Add(new Label
        {
            Text = setting.Label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(3, 6, 3, 6),
            Padding = new(4, 1, 4, 1)
        }, 0, row);
        settings.Controls.Add(editor, 1, row);
        editors.Add(setting.Key, editor);
        if (setting.Key == "mgba_gb_model")
            editor.TextChanged += (_, _) => RefreshBiosProfile();
    }

    private void RefreshBiosProfile()
    {
        var profile = rom is null ? null : core?.BiosFor(rom.Extension, romHeader,
            editors.GetValueOrDefault("mgba_gb_model")?.Text);
        if (profile != biosProfile)
            biosPath.Text = profile is null ? string.Empty
                : currentSelections?.BiosPaths.GetValueOrDefault(profile) ?? string.Empty;
        biosProfile = profile;
        biosPanel.Visible = profile is not null;
        if (profile is not null)
            biosLabel.Text = $"BIOS for {profile.Model} (optional)";
    }

    private void BrowseBios()
    {
        if (biosProfile is null)
            return;

        using var dialog = new OpenFileDialog
        {
            Title = $"Select {biosProfile.Model} BIOS",
            Filter = "BIOS files (*.bin;*.rom)|*.bin;*.rom|All files (*.*)|*.*",
            InitialDirectory = Path.GetDirectoryName(biosPath.TextLength > 0 ? biosPath.Text : rom?.ContainerPath),
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            biosProfile.ReadValidated(dialog.FileName);
            SetBiosSelection(dialog.FileName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError(error.Message);
        }
    }

    private void SetBiosSelection(string? path)
    {
        if (currentSelections is null || biosProfile is null)
            return;

        if (path is null)
            currentSelections.BiosPaths.Remove(biosProfile);
        else
            currentSelections.BiosPaths[biosProfile] = path;
        biosPath.Text = path ?? string.Empty;
    }

    private void BrowseDestination()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Save game executable",
            Filter = "Windows executable (*.exe)|*.exe",
            DefaultExt = "exe",
            FileName = Path.GetFileName(destination.Text),
            InitialDirectory = Path.GetDirectoryName(rom?.ContainerPath),
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            destination.Text = dialog.FileName;
    }

    private void BrowseIcon()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select an image for the game icon",
            Filter = "Icon images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files (*.*)|*.*",
            InitialDirectory = Path.GetDirectoryName(iconPath.TextLength > 0 ? iconPath.Text : rom?.ContainerPath),
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            gameIcon = GameIcon.FromFile(dialog.FileName);
            iconPath.Text = dialog.FileName;
            clearIcon.Enabled = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError(error.Message);
        }
    }

    private void ResetIcon()
    {
        gameIcon = null;
        iconPath.Clear();
        clearIcon.Enabled = false;
    }

    private void UpdateExport() => export.Enabled = core is not null && open.Enabled
        && (core.MameVersion is null || arcadeVerified) && !string.IsNullOrWhiteSpace(destination.Text);

    private async Task ExportAsync()
    {
        if (core is null || rom is null || (rom.IsArcadeSet && !arcadeVerified))
            return;

        var selectedCore = core;
        var selectedRom = rom;
        try
        {
            string output = Path.GetFullPath(destination.Text.Trim());
            if (!string.Equals(Path.GetExtension(output), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a destination ending in .exe.");

            if (File.Exists(output) && MessageBox.Show(this, $"Replace {Path.GetFileName(output)}?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            var values = editors.ToDictionary(pair => pair.Key, pair => pair.Value.Text, StringComparer.Ordinal);
            string? selectedBios = biosPath.TextLength == 0 ? null : biosPath.Text;
            var selectedIcon = gameIcon;
            export.Enabled = open.Enabled = openArcade.Enabled = browse.Enabled = destination.Enabled = false;
            biosPanel.Enabled = false;
            iconPanel.Enabled = false;
            coreSelector.Enabled = false;
            UseWaitCursor = true;
            await Task.Run(() => GameExporter.Export(selectedCore, selectedRom, output, values, selectedBios, selectedIcon));
            MessageBox.Show(this, $"Created:\n{output}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.ComponentModel.Win32Exception or NotSupportedException or InvalidDataException)
        {
            if (selectedRom.IsArcadeSet && error is InvalidDataException)
            {
                arcadeVerified = false;
                arcadeWarning.Text = error.Message;
                arcadeWarning.ForeColor = Color.DarkRed;
                arcadeWarning.Show();
            }
            ShowError(error.Message);
        }
        finally
        {
            UseWaitCursor = false;
            open.Enabled = openArcade.Enabled = browse.Enabled = destination.Enabled = true;
            biosPanel.Enabled = true;
            iconPanel.Enabled = true;
            coreSelector.Enabled = true;
            UpdateExport();
        }
    }

    private void ShowError(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);

    private sealed class SessionSelections
    {
        internal Dictionary<string, string> Settings { get; } = new(StringComparer.Ordinal);
        internal Dictionary<BiosProfile, string> BiosPaths { get; } = [];
    }
}
