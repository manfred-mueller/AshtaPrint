namespace AshtaPrint;

/// <summary>
/// Haupttab „Kameras“ mit den Unterreitern „Livebild“ und „AshtaCam“. Livebilder laufen nur im Reiter, der gerade zu sehen ist.
/// Ohne AshtaCam und ohne Angebot bleibt nur das Livebild, dann auch ohne Reiter.
/// </summary>
internal sealed class KamerasTab : TabPage
{
    private readonly TabControl _reiter = new() { Dock = DockStyle.Fill };
    private readonly Func<Einstellungen> _einstellungen;
    private readonly Action _speichern;
    private readonly CancellationToken _ende;
    private bool _bereit;

    public KamerasTab(KamerasSeite livebild, Func<Einstellungen> einstellungen, Action speichern, CancellationToken ende) : base("Kameras")
    {
        (_einstellungen, _speichern, _ende) = (einstellungen, speichern, ende);
        _reiter.TabPages.Add(livebild);
        Controls.Add(_reiter);
        Kopf();
        _reiter.SelectedIndexChanged += (_, _) =>
        {
            bool ashtaCam = _reiter.SelectedTab is AshtaCamSeite;
            if (!_bereit || _einstellungen().AshtaCamGewaehlt == ashtaCam) return;
            _einstellungen().AshtaCamGewaehlt = ashtaCam;
            _speichern();
        };
    }

    /// <summary>Den Reiter gibt es, sobald AshtaCam da ist. Vorher bietet er es an, solange das nicht abgelehnt ist.</summary>
    public void AshtaCamPruefen()
    {
        if (!_einstellungen().AshtaCamAusgeblendet || AshtaCamSeite.Finden() is not null) AshtaCam();
        if (_bereit) return;
        _bereit = true;
        if (_einstellungen().AshtaCamGewaehlt && _reiter.TabPages.OfType<AshtaCamSeite>().FirstOrDefault() is { } s) _reiter.SelectedTab = s;
    }

    /// <summary>Aus dem Menü: auch nach einer Ablehnung oder für eine neue Fassung.</summary>
    public Task AshtaCamEinrichtenAsync()
    {
        var s = AshtaCam();
        _reiter.SelectedTab = s;
        return s.AngebotZeigenAsync();
    }

    private AshtaCamSeite AshtaCam()
    {
        if (_reiter.TabPages.OfType<AshtaCamSeite>().FirstOrDefault() is { } da) return da;
        var s = new AshtaCamSeite(_ende);
        s.Abgelehnt += () =>
        {
            _einstellungen().AshtaCamAusgeblendet = true;
            _speichern();
            // Erst nach dem Klick, weil der Knopf mit dem Reiter verschwindet.
            BeginInvoke(() =>
            {
                _reiter.SelectedIndex = 0;
                s.Dispose();
                Kopf();
                MessageBox.Show(this, "In Ordnung. Falls du es dir anders überlegst, steht es unter „Hilfe > AshtaCam installieren …“.", Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        };
        _reiter.TabPages.Add(s);
        Kopf();
        return s;
    }

    /// <summary>Ein einzelner Reiter wäre nur Zierde.</summary>
    private void Kopf()
    {
        bool mehrere = _reiter.TabCount > 1;
        _reiter.Appearance = mehrere ? TabAppearance.Normal : TabAppearance.FlatButtons;
        _reiter.SizeMode = mehrere ? TabSizeMode.Normal : TabSizeMode.Fixed;
        _reiter.ItemSize = mehrere ? Size.Empty : new Size(0, 1);
    }
}
