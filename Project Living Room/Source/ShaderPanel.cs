using System.Net.Http;
using System.Text.Json;

namespace ProjectLivingRoom;

internal sealed class ShaderPanel : UserControl
{
    private readonly ShaderLibrary library = new();
    private readonly TreeView presets = new() { Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true, AccessibleName = "Shader presets" };
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = "Search presets and folders", AccessibleName = "Search shader presets" };
    private readonly Label folder = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label activeLabel = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button browse = new() { Text = "Browse Folder…", AutoSize = true };
    private readonly Button download = new() { AutoSize = true };
    private readonly Button open = new() { Text = "Open Preset…", AutoSize = true };
    private readonly Button use = new() { Text = "Use Preset", AutoSize = true };
    private readonly Button off = new() { Text = "Turn Off", AutoSize = true };
    private readonly Button save = new() { Text = "Save As…", AutoSize = true };
    private readonly Button delete = new() { Text = "Delete", AutoSize = true };
    private readonly Button reset = new() { Text = "Reset Defaults", AutoSize = true };
    private readonly ComboBox passSelector = new()
    {
        Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Shader pass"
    };
    private readonly TableLayoutPanel parameters = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2
    };
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<string, decimal> overrides = new(StringComparer.Ordinal);
    private ShaderLibraryLocation? location;
    private ShaderSelection? selected;
    private ShaderSelection? active;
    private ShaderPreset? loaded;
    private CoreProfile? core;
    private string? renderer;
    private string[] catalog = [];
    private Dictionary<string, Dictionary<string, string>> saved = new(StringComparer.OrdinalIgnoreCase);
    private bool initialized;
    private bool updatingTree;
    private bool downloading;
    private string? selectedSavedName;

    internal event Action<ShaderSelection?>? ActiveChanged;

    internal ShaderPanel()
    {
        Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(5) };
        layout.ColumnStyles.Add(new(SizeType.Percent, 46));
        layout.ColumnStyles.Add(new(SizeType.Percent, 54));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Absolute, 23));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Absolute, 22));
        layout.RowStyles.Add(new(SizeType.Absolute, 22));

        var libraryButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        libraryButtons.Controls.AddRange([browse, download, open]);
        layout.Controls.Add(libraryButtons, 0, 0);
        layout.SetColumnSpan(libraryButtons, 2);
        layout.Controls.Add(folder, 0, 1);
        layout.SetColumnSpan(folder, 2);
        layout.Controls.Add(search, 0, 2);
        layout.Controls.Add(passSelector, 1, 2);
        layout.Controls.Add(presets, 0, 3);
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        parameters.ColumnStyles.Add(new(SizeType.Percent, 66));
        parameters.ColumnStyles.Add(new(SizeType.Percent, 34));
        viewport.Controls.Add(parameters);
        layout.Controls.Add(viewport, 1, 3);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        actions.Controls.AddRange([use, off, save, delete, reset]);
        layout.Controls.Add(actions, 0, 4);
        layout.SetColumnSpan(actions, 2);
        layout.Controls.Add(activeLabel, 0, 5);
        layout.SetColumnSpan(activeLabel, 2);
        layout.Controls.Add(status, 0, 6);
        layout.SetColumnSpan(status, 2);
        Controls.Add(layout);

        browse.Click += (_, _) => Browse();
        download.Click += async (_, _) => await DownloadAsync();
        open.Click += (_, _) => OpenPreset();
        search.TextChanged += (_, _) => RefreshTree();
        presets.AfterSelect += (_, args) =>
        {
            if (!updatingTree && args.Node?.Tag is Entry entry)
                Inspect(entry.Selection, entry.SavedName);
        };
        passSelector.SelectedIndexChanged += (_, _) => ShowParameters();
        use.Click += (_, _) => SetActive(CurrentSelection());
        off.Click += (_, _) => SetActive(null);
        save.Click += (_, _) => SavePreset();
        delete.Click += (_, _) => DeletePreset();
        reset.Click += (_, _) => ResetParameters();
        UpdateActions();
    }

    internal void EnsureLibrary()
    {
        if (initialized)
            return;
        initialized = true;
        Run(() =>
        {
            location = library.Find();
            saved = library.SavedPresets.Read("presets");
            ReloadCatalog();
        });
    }

    internal void SetContext(CoreProfile? newCore, string? newRenderer, ShaderSelection? selection)
    {
        core = newCore;
        renderer = newRenderer;
        active = selection;
        UpdateActions();
    }

    private void SetActive(ShaderSelection? selection)
    {
        active = selection;
        ActiveChanged?.Invoke(selection);
        UpdateActions();
    }

    private void Browse()
    {
        using var picker = new FolderBrowserDialog { Description = "Select a RetroArch shader library", ShowNewFolderButton = false };
        if (location is not null)
            picker.SelectedPath = location.Folder;
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;
        Run(() =>
        {
            location = library.Choose(picker.SelectedPath);
            ReloadCatalog();
        });
    }

    private async Task DownloadAsync()
    {
        bool slang = core?.Disc != true || DiscPackage.ShaderExtension(core, renderer) == ".slangp";
        downloading = true;
        UpdateActions();
        status.Text = $"Downloading the Libretro {(slang ? "Slang" : "GLSL")} shader library…";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            location = await library.DownloadAsync(slang, timeout.Token);
            if (!IsDisposed)
                ReloadCatalog();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
                status.Text = "Shader download canceled or timed out.";
        }
        catch (Exception error) when (IsShaderError(error))
        {
            if (!IsDisposed)
                ShowError(error);
        }
        finally
        {
            downloading = false;
            if (!IsDisposed)
                UpdateActions();
        }
    }

    private void OpenPreset()
    {
        using var picker = new OpenFileDialog
        {
            Filter = "RetroArch shader presets (*.slangp;*.glslp)|*.slangp;*.glslp",
            InitialDirectory = location?.Folder ?? "",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) == DialogResult.OK)
        {
            Inspect(new(Path.GetFileNameWithoutExtension(picker.FileName), picker.FileName,
                location?.RetroArchRoot, new Dictionary<string, decimal>()), null);
        }
    }

    private void ReloadCatalog()
    {
        catalog = location is null ? [] : ShaderLibrary.ListPresets(location.Folder);
        folder.Text = location?.Folder ?? "Choose a shader directory or download the Libretro Slang library.";
        status.Text = catalog.Length == 0 ? "No library presets found." : $"{catalog.Length:N0} library presets";
        RefreshTree();
    }

    private sealed record Entry(ShaderSelection Selection, string? SavedName);
    private void RefreshTree()
    {
        string query = search.Text.Trim();
        bool Matches(string value) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        updatingTree = true;
        presets.BeginUpdate();
        try
        {
            presets.Nodes.Clear();
            var personal = presets.Nodes.Add("My Presets");
            var external = presets.Nodes.Add("Shader Library");
            foreach (string name in saved.Keys.Order(StringComparer.CurrentCultureIgnoreCase))
            {
                if (Matches(name) && ShaderSelection.Restore(name, saved[name]) is { } selection)
                    personal.Nodes.Add(new TreeNode(name) { Tag = new Entry(selection, name) });
            }
            if (location is not null)
            {
                var folders = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase) { [""] = external };
                foreach (string path in catalog)
                {
                    string relative = Path.GetRelativePath(location.Folder, path);
                    if (!Matches(relative))
                        continue;
                    var parent = external;
                    string key = "";
                    foreach (string part in relative.Split(Path.DirectorySeparatorChar).SkipLast(1))
                    {
                        key += part + "/";
                        if (!folders.TryGetValue(key, out var child))
                        {
                            child = parent.Nodes.Add(part);
                            folders.Add(key, child);
                        }
                        parent = child;
                    }
                    var selection = new ShaderSelection(Path.GetFileNameWithoutExtension(path), path,
                        location.RetroArchRoot, new Dictionary<string, decimal>());
                    parent.Nodes.Add(new TreeNode(Path.GetFileName(path)) { Tag = new Entry(selection, null), ToolTipText = relative });
                }
            }
            personal.Expand();
            if (query.Length > 0)
                external.ExpandAll();
            else
                external.Expand();
        }
        finally
        {
            presets.EndUpdate();
            updatingTree = false;
        }
    }

    private void Inspect(ShaderSelection selection, string? savedName)
    {
        selected = selection;
        selectedSavedName = savedName;
        loaded = null;
        passSelector.Items.Clear();
        overrides.Clear();
        Run(() =>
        {
            loaded = ShaderPreset.Load(selection);
            foreach (var (key, value) in selection.Overrides)
                overrides[key] = value;
            for (int i = 0; i < loaded.Passes.Count; i++)
                passSelector.Items.Add($"{i + 1}. {loaded.Passes[i].Name}");
            passSelector.SelectedIndex = 0;
            status.Text = $"{selection.Name} ({loaded.Passes.Count} passes)";
        });
        ShowParameters();
        UpdateActions();
    }

    private void ShowParameters()
    {
        parameters.SuspendLayout();
        try
        {
            while (parameters.Controls.Count > 0)
                parameters.Controls[0].Dispose();
            parameters.RowCount = 0;
            parameters.RowStyles.Clear();
            int pass = passSelector.SelectedIndex;
            if (loaded is null || pass < 0)
                return;
            var fields = loaded.Passes[pass].Parameters;
            if (fields.Length == 0)
                parameters.Controls.Add(new Label { Text = "This pass has no adjustable parameters.", AutoSize = true }, 0, 0);
            foreach (var field in fields)
            {
                int row = parameters.RowCount++;
                parameters.RowStyles.Add(new(SizeType.AutoSize));
                parameters.Controls.Add(new Label { Text = field.Label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
                decimal value = overrides.GetValueOrDefault(field.Id, loaded.GetValue(field));
                int precision = Math.Min(12, Math.Max(decimal.GetBits(field.Step)[3] >> 16 & 255,
                    decimal.GetBits(value)[3] >> 16 & 255));
                var editor = new NumericUpDown
                {
                    AccessibleName = field.Label, Dock = DockStyle.Top,
                    Minimum = field.Minimum, Maximum = field.Maximum,
                    Increment = field.Step, DecimalPlaces = precision,
                    Value = Math.Clamp(value, field.Minimum, field.Maximum)
                };
                editor.ValueChanged += (_, _) =>
                {
                    overrides[field.Id] = editor.Value;
                    if (use.Enabled)
                        status.Text = "Choose Use Preset to apply these edits.";
                };
                parameters.Controls.Add(editor, 1, row);
            }
        }
        finally
        {
            parameters.ResumeLayout();
        }
    }

    private void ResetParameters()
    {
        if (loaded is null)
            return;
        overrides.Clear();
        foreach (var field in loaded.Passes.SelectMany(pass => pass.Parameters))
            overrides[field.Id] = field.Default;
        ShowParameters();
    }

    private ShaderSelection CurrentSelection() =>
        selected! with { Overrides = new Dictionary<string, decimal>(overrides, StringComparer.Ordinal) };

    private void SavePreset()
    {
        if (loaded is null || FindForm() is not { } owner ||
            MainForm.PromptPresetName(owner, "Save Shader Preset", selectedSavedName ?? selected!.Name) is not string name)
            return;
        Run(() =>
        {
            var choice = CurrentSelection() with { Name = name };
            library.SavedPresets.Save("presets", name, choice.SaveValues());
            saved = library.SavedPresets.Read("presets");
            selected = choice;
            selectedSavedName = name;
            RefreshTree();
            status.Text = $"Saved {name} in My Presets.";
            UpdateActions();
        });
    }

    private void DeletePreset()
    {
        if (selectedSavedName is not string name ||
            MessageBox.Show(this, $"Delete shader preset \"{name}\"?", "Delete Shader Preset",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        Run(() =>
        {
            library.SavedPresets.Delete("presets", name);
            saved = library.SavedPresets.Read("presets");
            InspectEmpty();
            RefreshTree();
            status.Text = $"Deleted {name} from My Presets.";
        });
    }

    private void InspectEmpty()
    {
        selected = null;
        selectedSavedName = null;
        loaded = null;
        passSelector.Items.Clear();
        overrides.Clear();
        ShowParameters();
        UpdateActions();
    }

    private void UpdateActions()
    {
        bool compatible = core is not null && selected is not null && DiscPackage.SupportsShader(core, renderer, selected.Path);
        use.Enabled = loaded is not null && compatible;
        off.Enabled = active is not null;
        save.Enabled = reset.Enabled = loaded is not null;
        delete.Enabled = selectedSavedName is not null;
        browse.Enabled = download.Enabled = !downloading;
        download.Text = core?.Disc == true && DiscPackage.ShaderExtension(core, renderer) == ".glslp"
            ? "Download GLSL Shaders…" : "Download Slang Shaders…";
        bool activeCompatible = active is not null && core is not null && DiscPackage.SupportsShader(core, renderer, active.Path);
        activeLabel.Text = active is null ? "Active preset: Off"
            : activeCompatible ? $"Active preset: {active.Name}" : $"Active preset: {active.Name} (incompatible with this renderer)";
        if (loaded is not null && !compatible && !downloading)
            status.Text = core?.Disc == true
                ? $"This renderer requires a {DiscPackage.ShaderExtension(core, renderer)} preset."
                : "Shader export is available for RetroArch disc exports.";
        else if (loaded is not null && !downloading && status.Text.StartsWith("This renderer", StringComparison.Ordinal))
            status.Text = $"{selected!.Name} ({loaded.Passes.Count} passes)";
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception error) when (IsShaderError(error)) { ShowError(error); }
    }

    private static bool IsShaderError(Exception error) => error is IOException or UnauthorizedAccessException
        or InvalidDataException or ArgumentException or HttpRequestException or JsonException or NotSupportedException;

    private void ShowError(Exception error) =>
        MessageBox.Show(this, error.Message, "Shaders", MessageBoxButtons.OK, MessageBoxIcon.Error);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            lifetime.Cancel();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
