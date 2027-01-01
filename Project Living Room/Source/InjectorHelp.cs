using System.ComponentModel;
using System.Diagnostics;

namespace ProjectLivingRoom;

internal static class InjectorHelp
{
    private const string GitHubUrl = "https://github.com/EpicRangeTime/Project-Living-Room";
    private const string DiscordUrl = "https://discord.gg/TZAGXQbP22";
    private const string AuthorName = "Tyler Smith";
    private const string AuthorBio = "";
    private const string KoFiUrl = "https://ko-fi.com/epicrangetime";

    internal static ToolStripMenuItem CreateMenu(Form owner)
    {
        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add("GitHub", null, (_, _) => OpenLink(owner, GitHubUrl));
        help.DropDownItems.Add("Discord", null, (_, _) => OpenLink(owner, DiscordUrl));
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add("Credits", null, (_, _) => ShowCredits(owner));
        help.DropDownItems.Add("About", null, (_, _) => ShowAbout(owner));
        return help;
    }

    private static void ShowCredits(Form owner)
    {
        using var dialog = new Form
        {
            Text = "Credits",
            Icon = owner.Icon,
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MinimumSize = new Size(450, 320),
            ClientSize = new Size(670, 460),
            AutoScaleMode = AutoScaleMode.Dpi
        };

        var tabs = new TabControl { Dock = DockStyle.Fill };
        foreach (var core in CoreProfile.SupportedCores)
        {
            var notice = ReadNotice(core.LicensePath);
            AddCreditTab(tabs, core.Name, core.Id == "mgba" ? FormatMgbaNotice(notice) : notice, dialog);
        }

        var sdlLicensePath = Path.Combine(AppContext.BaseDirectory, "Resources", "Licenses", "SDL3.txt");
        AddCreditTab(tabs, "SDL3", ReadNotice(sdlLicensePath), dialog);
        AddCreditTab(tabs, "librashader",
            "librashader 0.12.0 by SnowflakePowered, Ronny Chan, and contributors."
            + Environment.NewLine + "https://github.com/SnowflakePowered/librashader"
            + Environment.NewLine + "Mozilla Public License 2.0"
            + Environment.NewLine + "https://www.mozilla.org/MPL/2.0/"
            + Environment.NewLine + "The injector includes the matching source and third-party notices in Resources.", dialog);
        AddCreditTab(tabs, "Artwork",
            "Synthetic Wood by Charlotte Baglioni and Dario Barresi, published by Poly Haven under CC0."
            + Environment.NewLine + "https://polyhaven.com/a/synthetic_wood"
            + Environment.NewLine + "https://creativecommons.org/publicdomain/zero/1.0/", dialog);

        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(6)
        };
        actions.Controls.Add(close);
        dialog.Controls.Add(tabs);
        dialog.Controls.Add(actions);
        dialog.CancelButton = close;
        dialog.ShowDialog(owner);
    }

    private static void AddCreditTab(TabControl tabs, string title, string text, Form owner)
    {
        var page = new TabPage(title) { Padding = new Padding(6) };
        var notice = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = SystemColors.Window,
            DetectUrls = true,
            Text = text
        };
        notice.LinkClicked += (_, args) => OpenLink(owner, args.LinkText);
        page.Controls.Add(notice);
        tabs.TabPages.Add(page);
    }

    private static string FormatMgbaNotice(string notice)
    {
        // Preserve the attribution, matching source information, and separate inih notice.
        var mplStart = notice.IndexOf("Complete notices follow.", StringComparison.Ordinal);
        var inihStart = notice.IndexOf("inih - BSD 3-Clause", StringComparison.Ordinal);
        if (mplStart < 0 || inihStart <= mplStart)
            return notice;

        return notice[..mplStart]
            + "Read the Mozilla Public License 2.0" + Environment.NewLine
            + "https://www.mozilla.org/MPL/2.0/" + Environment.NewLine + Environment.NewLine
            + notice[inihStart..];
    }

    private static string ReadNotice(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"The license notice could not be opened.{Environment.NewLine}{path}";
        }
    }

    private static void ShowAbout(Form owner)
    {
        var text = $"Project Living Room{Environment.NewLine}Version {Application.ProductVersion}"
            + $"{Environment.NewLine}{Environment.NewLine}Created by {AuthorName}";
        if (!string.IsNullOrWhiteSpace(AuthorBio))
            text += Environment.NewLine + Environment.NewLine + AuthorBio;

        using var dialog = new Form
        {
            Text = "About Project Living Room",
            Icon = owner.Icon,
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.FixedSingle,
            MaximizeBox = false,
            MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var content = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16),
            MinimumSize = new Size(320, 0)
        };
        content.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(480, 0)
        });
        var support = new LinkLabel
        {
            Text = "Support me on Ko-fi",
            AutoSize = true,
            Margin = new Padding(3, 12, 3, 12)
        };
        support.LinkClicked += (_, _) => OpenLink(dialog, KoFiUrl);
        content.Controls.Add(support);

        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        content.Controls.Add(close);
        dialog.Controls.Add(content);
        dialog.AcceptButton = close;
        dialog.CancelButton = close;
        dialog.ShowDialog(owner);
    }

    private static void OpenLink(Form owner, string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var link)
            || (link.Scheme != Uri.UriSchemeHttps && link.Scheme != Uri.UriSchemeHttp))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(owner, $"Couldn't open {link.AbsoluteUri}", "Open link",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
