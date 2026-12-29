using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Zeile zum Auswählen einer Kamera, für die Tabs „KI“ und „Tagebuch“.</summary>
internal sealed class KameraWahl : FlowLayoutPanel
{
    private readonly ComboBox _welche = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Anchor = AnchorStyles.Left };
    private readonly Button _holen = new() { Text = "Kamerabild", AutoSize = true };
    private readonly Button _live = new() { Text = "Livebild", AutoSize = true, Enabled = false };
    private readonly Button _vlc = new() { Text = "In VLC öffnen", AutoSize = true, Enabled = false };
    private readonly Button _verwalten = new() { Text = "Kameras …", AutoSize = true };
    private readonly Func<DruckKontext> _kontext;
    private readonly Func<Einstellungen> _einstellungen;
    private readonly Action _speichern;
    private readonly CancellationToken _ende;
    private bool _laeuft, _fuellt, _erlaubt = true;

    /// <summary>Das Holen beginnt.</summary>
    public event Action? Beginnt;
    /// <summary>Fertiges Bild und Name der Kamera.</summary>
    public event Action<byte[], string>? Geholt;
    /// <summary>Kein Bild. Die Meldung hat der Benutzer schon gesehen.</summary>
    public event Action? Gescheitert;

    public KameraWahl(Func<DruckKontext> kontext, Func<Einstellungen> einstellungen, Action speichern, CancellationToken ende)
    {
        (_kontext, _einstellungen, _speichern, _ende) = (kontext, einstellungen, speichern, ende);
        AutoSize = true;
        Dock = DockStyle.Fill;
        Margin = new Padding(0);
        Controls.AddRange([_welche, _holen, _live, _vlc, _verwalten]);
        _holen.Click += async (_, _) => await HolenAsync();
        _live.Click += (_, _) => { if (_welche.SelectedItem is KameraEinstellung k) LivebildFenster.Oeffnen(k, () => _kontext().Pi, _ende); };
        _vlc.Click += (_, _) => { if (_welche.SelectedItem is KameraEinstellung k) Vlc.Oeffnen(this, k); };
        _verwalten.Click += (_, _) => Verwalten();
        _welche.SelectedIndexChanged += (_, _) =>
        {
            Knoepfe();
            if (_fuellt || _welche.SelectedItem is not KameraEinstellung k) return;
            _einstellungen().LetzteKamera = k.Id;
            _speichern();
        };
        // Der andere Tab kann die Liste geändert haben.
        VisibleChanged += (_, _) => { if (Visible) Fuellen(); };
    }

    /// <summary>Darf gerade ein Bild geholt werden? Im Tagebuch nur mit gewähltem Eintrag.</summary>
    public void Erlaube(bool ja) { _erlaubt = ja; Knoepfe(); }

    private void Fuellen()
    {
        var e = _einstellungen();
        _fuellt = true;
        _welche.Items.Clear();
        _welche.Items.Add(e.OctoPrintKamera);
        _welche.Items.AddRange([.. e.WeitereKameras]);
        _welche.SelectedIndex = 1 + e.WeitereKameras.FindIndex(k => k.Id == e.LetzteKamera);
        _fuellt = false;
        Knoepfe();
    }

    private void Knoepfe()
    {
        _holen.Enabled = _erlaubt && !_laeuft;
        _vlc.Enabled = _welche.SelectedItem is KameraEinstellung { Livebild.Length: > 0 };
        // Bei der OctoPrint-Kamera nennt OctoPrint selbst die Adresse.
        _live.Enabled = _vlc.Enabled || _welche.SelectedItem is KameraEinstellung { IstOctoPrint: true };
    }

    private void Verwalten()
    {
        var e = _einstellungen();
        using var d = new KamerasDialog([e.OctoPrintKamera, .. e.WeitereKameras], _welche.SelectedIndex, _kontext().Pi, _ende);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        e.OctoPrintKamera = d.Ergebnis[0];
        e.WeitereKameras = [.. d.Ergebnis.Skip(1)];
        e.LetzteKamera = d.Gewaehlt;
        _speichern();
        Fuellen();
    }

    private async Task HolenAsync()
    {
        if (_laeuft || _welche.SelectedItem is not KameraEinstellung k) return;
        _laeuft = true;
        Knoepfe();
        Beginnt?.Invoke();
        try
        {
            var bild = await Foto.VonKameraAsync(k, _kontext().Pi, _ende);
            if (!IsDisposed) Geholt?.Invoke(bild, k.Name);
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            Gescheitert?.Invoke();
            MessageBox.Show(this, $"Von „{k.Name}“ kam kein Bild.\n\n{ex.Message}", Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally { _laeuft = false; if (!IsDisposed) Knoepfe(); }
    }
}
