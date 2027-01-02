namespace AshtaPrint;

/// <summary>Version, Lizenz, Links und Markenhinweis.</summary>
internal sealed class UeberDialog : Form
{
    public UeberDialog(Action<string> oeffnen)
    {
        Text = "Über " + Program.Titel;
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var logo = new PictureBox { Image = Startbild.LadeLogo(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(130, 130), Margin = new Padding(0, 0, 16, 0) };
        var titel = new Label { Text = Program.Titel, Font = new Font(Font.FontFamily, 18, FontStyle.Bold), AutoSize = true, Margin = new Padding(0) };

        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Margin = new Padding(0) };
        t.Controls.Add(titel);
        // Hinter einem Pluszeichen steht nur die Kennung des Quellcode-Stands.
        t.Controls.Add(Absatz("Version " + Fassung(), 0));
        t.Controls.Add(Absatz("© 2026 Manfred Mueller\nLizenziert unter der GNU General Public License, Version 2.", 10));
        t.Controls.Add(Verweis("Webseite", "https://manfred-mueller.org/AshtaPrint/"));
        t.Controls.Add(Verweis("Quellcode auf GitHub", "https://github.com/manfred-mueller/AshtaPrint"));
        t.Controls.Add(Verweis("Lizenztext", "https://github.com/manfred-mueller/AshtaPrint/blob/main/LICENSE"));
        t.Controls.Add(Absatz("Kompatibel mit OctoPrint. AshtaPrint gehört nicht zum OctoPrint-Projekt und wird nicht von ihm unterstützt.", 10));
        t.Controls.Add(Verweis("OctoPrint ist eine eingetragene Marke.", "https://octoprint.org"));
        t.Controls.Add(Verweis("Das Livebild verwendet go2rtc (MIT-Lizenz, © 2022 Alexey Khit).", "https://github.com/AlexxIT/go2rtc"));
        t.Controls.Add(Absatz("Falls dein Benchy sinkt, dein Filament streikt oder die Welt untergeht: AshtaPrint war's nicht. Deshalb gibt es auch keine Gewährleistung.", 12));
        var ernst = Absatz("Im Ernst: AshtaPrint macht nur Vorschläge, die Entscheidung triffst du. Lass den Drucker nicht unbeaufsichtigt laufen. Im Übrigen gelten die Regelungen der GPL 2.", 0);
        ernst.Font = new Font(Font, FontStyle.Italic);
        t.Controls.Add(ernst);
        Disposed += (_, _) => { logo.Image?.Dispose(); titel.Font.Dispose(); ernst.Font.Dispose(); };
        var ok = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right, Margin = new Padding(0, 14, 0, 0) };
        t.Controls.Add(ok);

        var aussen = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Location = new Point(16, 16) };
        aussen.Controls.Add(logo, 0, 0);
        aussen.Controls.Add(t, 1, 0);
        Controls.Add(aussen);
        AcceptButton = CancelButton = ok;
        ActiveControl = ok;

        static Label Absatz(string text, int oben) =>
            new() { Text = text, AutoSize = true, MaximumSize = new Size(400, 0), Margin = new Padding(0, oben, 0, 6) };

        LinkLabel Verweis(string text, string ziel)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
            l.LinkClicked += (_, _) => oeffnen(ziel);
            return l;
        }
    }

    /// <summary>„0.12.0 (Build 60)“. Die Buildnummer ist die letzte Stelle der Dateiversion, siehe Directory.Build.targets.</summary>
    private static string Fassung()
    {
        var datei = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyFileVersionAttribute>(typeof(UeberDialog).Assembly)?.Version;
        var version = Application.ProductVersion.Split('+')[0];
        return Version.TryParse(datei, out var v) && v.Revision > 0 ? $"{version} (Build {v.Revision})" : version;
    }
}
