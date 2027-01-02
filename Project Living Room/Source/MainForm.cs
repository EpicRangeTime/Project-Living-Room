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
        Width = 265, AccessibleName = "Emulator"
    };
    private readonly FlowLayoutPanel coreSelectorRow = new()
    {
        Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Visible = false
    };
    private readonly PresetStore presets;
    private readonly ComboBox presetSelector = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 265, AccessibleName = "Settings preset"
    };
    private readonly Button savePreset = new() { Text = "Save…", AutoSize = true };
    private readonly Button loadPreset = new() { Text = "Load", AutoSize = true, Enabled = false };
    private readonly Button deletePreset = new() { Text = "Delete", AutoSize = true, Enabled = false };
    private readonly FlowLayoutPanel presetRow = new()
    {
        Dock = DockStyle.Top, AutoSize = true, WrapContents = false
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
    private readonly TabControl settingsTabs = new() { Dock = DockStyle.Fill };
    private readonly ShaderPanel shaders = new();
    private readonly TabPage shadersTab = new("Shaders");
    private readonly FlowLayoutPanel shaderRow = new() { Dock = DockStyle.Top, AutoSize = true };
    private readonly Label shaderSummary = new() { AutoSize = true, Anchor = AnchorStyles.Left };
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
    private readonly ToolStripMenuItem openRomMenu = new("&Open Rom");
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
    private readonly Dictionary<BiosProfile, string> playStationBios = [];
    private BiosProfile? biosProfile;
    private Dictionary<BiosProfile, string>? SelectedBiosPaths =>
        core?.Id is "swanstation" or "pcsx_rearmed" ? playStationBios : currentSelections?.BiosPaths;
    private SessionSelections? currentSelections;
    private GameIcon? gameIcon;

    internal MainForm() : this(new PresetStore(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Project Living Room", "Presets")))
    {
    }

    internal MainForm(PresetStore presets)
    {
        this.presets = presets;
        Text = "Project Living Room";
        using var iconResource = typeof(MainForm).Assembly.GetManifestResourceStream("ProjectLivingRoom.RCA.ico")!;
        appIcon = new Icon(iconResource);
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new(590, 400);
        Size = new(900, 775);
        AutoScaleMode = AutoScaleMode.Dpi;

        var menu = new MenuStrip();
        foreach (var system in RomSystem.Available)
        {
            var item = new ToolStripMenuItem(system.Name);
            item.Click += (_, _) => OpenRom(system);
            openRomMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(openRomMenu);
        menu.Items.Add(InjectorHelp.CreateMenu(this));
        MainMenuStrip = menu;

        wallTexture = LoadWallTexture();
        var wall = new Panel
        {
            Dock = DockStyle.Fill, Padding = new(0, 36, 0, 36),
            BackgroundImage = wallTexture, BackgroundImageLayout = ImageLayout.Tile
        };
        startupFont = new Font(Font.FontFamily, 13f, FontStyle.Bold);
        emptyState.ColumnStyles.Add(new(SizeType.Percent, 100));
        emptyState.RowStyles.Add(new(SizeType.Percent, 100));
        emptyState.Controls.Add(new Label
        {
            Text = "Choose a system from Open Rom.", AutoSize = true, Anchor = AnchorStyles.None,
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
        var settingsTab = new TabPage("Settings");
        var chooseShader = new Button { Text = "Choose Shader…", AutoSize = true };
        chooseShader.Click += (_, _) => settingsTabs.SelectedTab = shadersTab;
        shaderRow.Controls.AddRange([shaderSummary, chooseShader]);
        settingsViewport.Controls.Add(settings);
        settingsTab.Controls.Add(settingsViewport);
        settingsTab.Controls.Add(shaderRow);
        shadersTab.Controls.Add(shaders);
        settingsTabs.TabPages.AddRange([settingsTab, shadersTab]);
        settingsTabs.SelectedIndexChanged += (_, _) =>
        {
            if (settingsTabs.SelectedTab == shadersTab)
                shaders.EnsureLibrary();
        };
        shaders.ActiveChanged += SetShader;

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
        presetRow.Controls.Add(new Label { Text = "Preset", AutoSize = true, Anchor = AnchorStyles.Left });
        presetRow.Controls.Add(presetSelector);
        presetRow.Controls.Add(savePreset);
        presetRow.Controls.Add(loadPreset);
        presetRow.Controls.Add(deletePreset);
        header.Controls.Add(presetRow, 0, 2);
        header.Controls.Add(arcadeWarning, 0, 3);
        header.SizeChanged += (_, _) => arcadeWarning.MaximumSize = new Size(Math.Max(header.Width - 12, 1), 0);
        foreground.Controls.Add(header, 0, 0);
        foreground.Controls.Add(settingsTabs, 0, 1);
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
        presetSelector.SelectedIndexChanged += (_, _) => UpdatePresetActions();
        savePreset.Click += (_, _) => SavePreset();
        loadPreset.Click += (_, _) => LoadPreset();
        deletePreset.Click += (_, _) => DeletePreset();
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

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.O) || !openRomMenu.Enabled)
            return base.ProcessCmdKey(ref msg, keyData);

        openRomMenu.Select();
        openRomMenu.ShowDropDown();
        return true;
    }

    private void OpenRom(RomSystem system)
    {
        using var dialog = new OpenFileDialog
        {
            Title = system.IsFlash ? "Open Flash game" : $"Open ROM for {system.Name}",
            Filter = system.Filter,
            InitialDirectory = lastRomFolder ?? string.Empty,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        lastRomFolder = Path.GetDirectoryName(dialog.FileName);
        LoadRom(dialog.FileName, system);
    }

    private void LoadRom(string fileName, RomSystem system)
    {
        try
        {
            if (system.IsArcade)
            {
                if (!RomSource.IsZip(fileName))
                    throw new InvalidDataException("Choose a MAME ROM-set ZIP.");

                LoadSource(RomSource.FromFile(fileName), system.Cores);
                return;
            }

            var selected = !system.IsDisc && !system.IsFlash && RomSource.IsZip(fileName) ? SelectArchiveRom(fileName, system) : RomSource.FromFile(fileName);
            if (selected is null)
                return;

            var matches = system.Supports(selected.FileName)
                ? system.Cores.Where(core => core.Supports(selected.FileName)).ToArray()
                : [];
            if (matches.Length == 0)
                throw new InvalidDataException($"No emulator available for this type of file on {system.Name}.");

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
        var header = selected.IsArcadeSet || selectedCore.Disc || selectedCore.Flash ? [] : selected.ReadHeader(BiosProfile.RomHeaderSize);
        var outputPath = selected.DefaultOutputPath;

        if (selectedCore.Disc)
            _ = DiscContent.GetFiles(selected, selectedCore);
        if (selectedCore.Flash)
            FlashContent.Validate(selected);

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

    private RomSource? SelectArchiveRom(string archivePath, RomSystem system)
    {
        var candidates = RomSource.FindInZip(archivePath, system);
        if (candidates.Length == 0)
            throw new InvalidDataException($"The ZIP archive contains no {system.Name} cartridge ROMs up to 32 MiB.");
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
        if (!selectedCore.Flash)
            AddSetting(new("player.title", "Window title", selectedRom.Title, []));
        AddSetting(new("player.display", "Display mode", "Windowed", ["Windowed", "Fullscreen"]));
        if (!selectedCore.Flash)
            AddSetting(new("player.scale", "Window scale", "3×", ["1×", "2×", "3×", "4×"]));
        foreach (var option in coreSettings)
            AddSetting(option);
        settings.ResumeLayout();
        RefreshBiosProfile();
        RefreshShaderContext();
        try
        {
            ShowPresets(presets.Read(core.Id).Keys);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowPresets([]);
            ShowError($"Could not read settings presets for {core.Name}.\n\n{error.Message}");
        }
    }

    private void ShowPresets(IEnumerable<string> names, string? selectedName = null)
    {
        presetSelector.Items.Clear();
        presetSelector.Items.AddRange(names.Order(StringComparer.CurrentCultureIgnoreCase).ToArray());
        presetSelector.SelectedItem = selectedName;
        if (presetSelector.SelectedIndex < 0 && presetSelector.Items.Count > 0)
            presetSelector.SelectedIndex = 0;
        UpdatePresetActions();
    }

    private void UpdatePresetActions() => loadPreset.Enabled = deletePreset.Enabled = presetSelector.SelectedIndex >= 0;

    private void SavePreset()
    {
        if (core is null || PromptPresetName(this, "Save Settings Preset", presetSelector.SelectedItem as string ?? "") is not string name)
            return;

        var values = editors.Where(pair => pair.Key != "player.title")
            .ToDictionary(pair => pair.Key, pair => pair.Value.Text, StringComparer.Ordinal);
        if (currentSelections?.Shader is { } shader)
        {
            values["shader.name"] = shader.Name;
            foreach (var (key, value) in shader.SaveValues())
                values["shader." + key] = value;
        }
        try
        {
            ShowPresets(presets.Save(core.Id, name, values), name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowError($"Could not save the settings preset.\n\n{error.Message}");
        }
    }

    internal static string? PromptPresetName(Form owner, string title, string initialName)
    {
        using var dialog = new Form
        {
            Text = title, Icon = owner.Icon, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false, MaximizeBox = false, AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(350, 110)
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(8), ColumnCount = 1 };
        var name = new TextBox
        {
            Dock = DockStyle.Top, AccessibleName = "Preset name", Text = initialName
        };
        var save = new Button
        {
            Text = "Save", AutoSize = true, DialogResult = DialogResult.OK,
            Enabled = !string.IsNullOrWhiteSpace(name.Text)
        };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true
        };
        buttons.Controls.AddRange([cancel, save]);
        layout.Controls.Add(new Label { Text = "Preset name", AutoSize = true }, 0, 0);
        layout.Controls.Add(name, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        name.TextChanged += (_, _) => save.Enabled = !string.IsNullOrWhiteSpace(name.Text);
        dialog.ActiveControl = name;
        name.SelectAll();
        return dialog.ShowDialog(owner) == DialogResult.OK ? name.Text.Trim() : null;
    }

    private void LoadPreset()
    {
        if (core is null || presetSelector.SelectedItem is not string name)
            return;

        try
        {
            var catalog = presets.Read(core.Id);
            if (!catalog.TryGetValue(name, out var values))
            {
                ShowPresets(catalog.Keys);
                ShowError($"The settings preset \"{name}\" is no longer available.");
                return;
            }

            foreach (var (key, value) in values)
            {
                if (key == "player.title" || !editors.TryGetValue(key, out var editor))
                    continue;
                if (editor is ComboBox list)
                {
                    if (list.Items.Contains(value))
                        list.SelectedItem = value;
                }
                else
                {
                    editor.Text = value;
                }
            }
            var shaderValues = values.Where(pair => pair.Key.StartsWith("shader.", StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key[7..], pair => pair.Value, StringComparer.Ordinal);
            SetShader(ShaderSelection.Restore(shaderValues.GetValueOrDefault("name") ?? name, shaderValues));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowError($"Could not load the settings preset.\n\n{error.Message}");
        }
    }

    private void DeletePreset()
    {
        if (core is not { } selectedCore || presetSelector.SelectedItem is not string name)
            return;

        if (MessageBox.Show(this, $"Delete the preset \"{name}\" for {selectedCore.Name}?", "Delete Settings Preset",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        try
        {
            ShowPresets(presets.Delete(selectedCore.Id, name));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowError($"Could not delete the settings preset.\n\n{error.Message}");
        }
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
        ShowPresets([]);
        rom = null;
        romHeader = [];
        currentSelections = null;
        RefreshShaderContext();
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
        if (setting.Key is "mgba_gb_model" or "player.psxRegion")
            editor.TextChanged += (_, _) => RefreshBiosProfile();
        if (setting.Key == "swanstation_GPU_Renderer")
            editor.TextChanged += (_, _) => RefreshShaderContext();
    }

    private string? ShaderRenderer => editors.GetValueOrDefault("swanstation_GPU_Renderer")?.Text;

    private void SetShader(ShaderSelection? selection)
    {
        if (currentSelections is not null)
            currentSelections.Shader = selection;
        RefreshShaderContext();
    }

    private void RefreshShaderContext()
    {
        bool flash = core?.Flash == true;
        shaderRow.Visible = !flash;
        if (flash)
            settingsTabs.TabPages.Remove(shadersTab);
        else if (!settingsTabs.TabPages.Contains(shadersTab))
            settingsTabs.TabPages.Add(shadersTab);

        var shader = flash ? null : currentSelections?.Shader;
        shaderSummary.Text = $"Shader preset: {shader?.Name ?? "Off"}";
        shaders.SetContext(flash ? null : core, ShaderRenderer, shader);
    }

    private void RefreshBiosProfile()
    {
        var profile = rom is null ? null : core?.BiosFor(rom.Extension, romHeader,
            editors.GetValueOrDefault(core.Disc ? "player.psxRegion" : "mgba_gb_model")?.Text);
        if (profile != biosProfile)
            biosPath.Text = profile is null ? string.Empty
                : SelectedBiosPaths?.GetValueOrDefault(profile) ?? string.Empty;
        biosProfile = profile;
        biosPanel.Visible = profile is not null;
        if (profile is not null)
            biosLabel.Text = $"BIOS for {profile.Model} ({(core?.Id == "swanstation" ? "required" : "optional")})";
        UpdateExport();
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
        if (SelectedBiosPaths is not { } savedPaths || biosProfile is null)
            return;

        if (path is null)
            savedPaths.Remove(biosProfile);
        else
            savedPaths[biosProfile] = path;
        biosPath.Text = path ?? string.Empty;
        UpdateExport();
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

    private void UpdateExport() => export.Enabled = core is not null && openRomMenu.Enabled
        && (core.MameVersion is null || arcadeVerified)
        && (core.Id != "swanstation" || biosPath.TextLength != 0) && !string.IsNullOrWhiteSpace(destination.Text);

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
            var selectedShader = selectedCore.Flash ? null : currentSelections?.Shader;
            if (selectedShader is not null)
            {
                if (!DiscPackage.SupportsShader(selectedCore, ShaderRenderer, selectedShader.Path))
                    throw new ArgumentException($"The active shader preset is incompatible with {selectedCore.Name} and its current video driver. Choose another preset or turn shaders off.");
                if (MessageBox.Show(this, $"Embed \"{selectedShader.Name}\" and the shader files and textures it uses?\n\nConfirm that you have permission to include these files and will follow their license terms if you share the EXE.",
                    "Embed Shader Preset", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }
            export.Enabled = openRomMenu.Enabled = browse.Enabled = destination.Enabled = false;
            biosPanel.Enabled = false;
            iconPanel.Enabled = false;
            coreSelector.Enabled = presetRow.Enabled = settingsTabs.Enabled = false;
            UseWaitCursor = true;
            await Task.Run(() => GameExporter.Export(selectedCore, selectedRom, output, values, selectedBios, selectedIcon, selectedShader));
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
            openRomMenu.Enabled = browse.Enabled = destination.Enabled = true;
            biosPanel.Enabled = true;
            iconPanel.Enabled = true;
            coreSelector.Enabled = presetRow.Enabled = settingsTabs.Enabled = true;
            UpdateExport();
        }
    }

    private void ShowError(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);

    private sealed class SessionSelections
    {
        internal Dictionary<string, string> Settings { get; } = new(StringComparer.Ordinal);
        internal Dictionary<BiosProfile, string> BiosPaths { get; } = [];
        internal ShaderSelection? Shader { get; set; }
    }
}
