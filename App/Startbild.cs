namespace AshtaPrint;

/// <summary>Großes Logo mit Hinweis. Liegt über der OctoPrint-Ansicht, bis dort eine Seite zu sehen ist.</summary>
internal sealed class Startbild : TableLayoutPanel
{
    private readonly PictureBox _logo = new() { Image = LadeLogo(), SizeMode = PictureBoxSizeMode.Zoom, Anchor = AnchorStyles.None };
    private readonly Label _titel = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(3, 16, 3, 6) };
    private readonly Label _text = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Button _knopf = new() { Text = "Jetzt versuchen", AutoSize = true, Anchor = AnchorStyles.None, Margin = new Padding(3, 14, 3, 3), Visible = false };

    public event EventHandler? Versuchen;

    public Startbild()
    {
        Dock = DockStyle.Fill;
        ColumnCount = 1;
        RowCount = 6;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        for (int i = 0; i < 4; i++) RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        Controls.Add(_logo, 0, 1);
        Controls.Add(_titel, 0, 2);
        Controls.Add(_text, 0, 3);
        Controls.Add(_knopf, 0, 4);
        _titel.Font = new Font("Segoe UI", 16, FontStyle.Bold);
        _knopf.Click += (_, _) => Versuchen?.Invoke(this, EventArgs.Empty);
    }

    public void Zeige(string titel, string text = "", bool knopf = false)
    {
        if (Visible && _titel.Text == titel && _text.Text == text) return;
        _titel.Text = titel;
        _text.Text = text;
        _knopf.Visible = knopf;
        Visible = true;
        BringToFront();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        // Groß, aber Text und Knopf behalten auch im kleinsten Fenster Platz.
        int seite = Math.Clamp(Math.Min(Width, Height) / 2, 80, LogicalToDeviceUnits(420));
        _logo.Size = new Size(seite, seite);
        _text.MaximumSize = new Size(Math.Max(200, Width - 40), 0);
        base.OnSizeChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _logo.Image?.Dispose(); _titel.Font.Dispose(); }
        base.Dispose(disposing);
    }

    public static Image LadeLogo()
    {
        using var quelle = typeof(Startbild).Assembly.GetManifestResourceStream("logo.png")!;
        using var bild = Image.FromStream(quelle);
        return new Bitmap(bild);   // Kopie, weil Image.FromStream den Strom offen halten müsste
    }
}
