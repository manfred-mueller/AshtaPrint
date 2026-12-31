using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Zeigt, ob Cura und OctoPrint bereit sind, und hilft beim fehlenden Teil weiter. Ohne Klick passiert nichts.</summary>
internal sealed class EinrichtungDialog : Form
{
    private const string Anleitung = "https://manfred-mueller.org/AshtaPrint/octoprint.html";

    private readonly string _adresse;
    private readonly bool _verbunden;
    private readonly Action<string> _oeffnen;
    private readonly CancellationTokenSource _ende = new();
    private readonly Abschnitt _cura = new("Cura"), _octo = new("OctoPrint");
    private readonly CheckBox _nichtMehr = new() { Text = "Beim Start nicht mehr zeigen", AutoSize = true, Margin = new Padding(3, 10, 3, 3) };

    /// <summary>Der Benutzer möchte sich mit OctoPrint verbinden. Das Fenster ist dann schon zu.</summary>
    public bool Verbinden { get; private set; }
    public bool NichtMehrZeigen => _nichtMehr.Checked;

    /// <param name="verbunden">Ist schon ein Schlüssel für OctoPrint gespeichert?</param>
    public EinrichtungDialog(string adresse, bool verbunden, bool ausgeblendet, Action<string> oeffnen)
    {
        (_adresse, _verbunden, _oeffnen) = (adresse, verbunden, oeffnen);
        Text = "Einrichtungshilfe";
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        _nichtMehr.Checked = ausgeblendet;

        var zu = new Button { Text = "Schließen", AutoSize = true, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right };
        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Location = new Point(12, 12) };
        t.Controls.Add(new Label { Text = "AshtaPrint arbeitet mit zwei Programmen zusammen: Cura macht aus einem Modell die Druckdatei, OctoPrint steuert den Drucker.", AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 3, 3, 8) });
        t.Controls.Add(_cura);
        t.Controls.Add(_octo);
        t.Controls.Add(new Label { Text = "Du findest dieses Fenster jederzeit unter „Hilfe > Einrichtungshilfe …“.", AutoSize = true, Margin = new Padding(3, 10, 3, 0) });
        t.Controls.Add(_nichtMehr);
        t.Controls.Add(zu);
        Controls.Add(t);
        AcceptButton = CancelButton = zu;
        ActiveControl = zu;
        Shown += async (_, _) => { CuraZeigen(); await OctoPrintSuchenAsync(); };
        // Cura kann inzwischen installiert oder neu gestartet worden sein.
        Activated += (_, _) => { if (_cura.Bereit) CuraZeigen(); };
        FormClosed += (_, _) => _ende.Cancel();
    }

    /// <summary>Fehlt etwas, bei dem das Fenster helfen kann? Ein ausgeschalteter Pi zählt nicht, wenn die Verbindung schon eingerichtet ist.</summary>
    public static bool Noetig(bool verbunden) =>
        !verbunden || Cura.Installiert() is not { } v || v < Cura.Mindestens || Cura.Erweiterung(v) is ErweiterungsStand.Fehlt;

    private void CuraZeigen()
    {
        var version = Cura.Installiert();
        (string Text, Action Klick) seite = ("Download-Seite öffnen", () => _oeffnen(Cura.Downloadseite));
        if (version is null)
            _cura.Zeige(false, "Cura ist auf diesem PC nicht installiert. Nutzt du ein anderes Programm zum Slicen, brauchst du es nicht.", ("Cura installieren …", CuraInstallieren), seite);
        else if (version < Cura.Mindestens)
            _cura.Zeige(false, $"Cura {version} ist zu alt für die Verbindung mit AshtaPrint. Nötig ist mindestens Cura {Cura.Mindestens}.", seite);
        else
            switch (Cura.Erweiterung(version))
            {
                case ErweiterungsStand.Da: _cura.Zeige(true, $"Cura {version} ist mit AshtaPrint verbunden."); break;
                case ErweiterungsStand.NachNeustart: _cura.Zeige(false, "Fast fertig: Beende Cura und starte es neu. Dann ist es mit AshtaPrint verbunden."); break;
                case ErweiterungsStand.Veraltet: _cura.Zeige(true, $"Cura {version} ist mit AshtaPrint verbunden. Für die Erweiterung gibt es eine neue Fassung.", ("Erneuern …", CuraVerbinden)); break;
                default: _cura.Zeige(false, $"Cura {version} ist installiert, aber noch nicht mit AshtaPrint verbunden.", ("Mit Cura verbinden …", CuraVerbinden)); break;
            }
    }

    private void CuraVerbinden()
    {
        using (var d = new CuraDialog()) d.ShowDialog(this);
        CuraZeigen();
    }

    private async void CuraInstallieren()
    {
        if (MessageBox.Show(this, "Cura jetzt installieren?\n\nWindows lädt das Setup von UltiMaker herunter, das sind mehrere hundert MB. Ein eigenes Fenster zeigt den Fortschritt, und Windows fragt nach Administratorrechten.",
            Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _cura.Arbeitet("Cura wird installiert. Das kann einige Minuten dauern …");
        bool ok;
        try { ok = await Cura.InstallierenAsync(_ende.Token); }
        catch (OperationCanceledException) { return; }
        if (IsDisposed) return;
        CuraZeigen();
        if (!ok && Cura.Installiert() is null &&
            MessageBox.Show(this, "Cura wurde nicht installiert. Möchtest du es selbst von der Webseite von UltiMaker herunterladen?", Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            _oeffnen(Cura.Downloadseite);
    }

    private async Task OctoPrintSuchenAsync()
    {
        _octo.Arbeitet($"Suche OctoPrint unter {_adresse} …");
        bool rechner = false, octoprint = false;
        try
        {
            rechner = await OctoPrintClient.ErreichbarAsync(OctoPrintClient.BasisAdresse(_adresse), TimeSpan.FromSeconds(5), _ende.Token);
            if (rechner)
            {
                using var c = new OctoPrintClient(_adresse);
                octoprint = await c.KannAnfragenAsync(_ende.Token);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or ArgumentException or OperationCanceledException) { }
        if (IsDisposed || _ende.IsCancellationRequested) return;

        if (octoprint && _verbunden) _octo.Zeige(true, $"OctoPrint ist erreichbar und mit AshtaPrint verbunden.");
        else if (octoprint) _octo.Zeige(false, "OctoPrint ist erreichbar, aber noch nicht mit AshtaPrint verbunden. In deinem Browser bestätigst du die Verbindung einmal.",
            ("Verbinden …", () => { Verbinden = true; DialogResult = DialogResult.OK; }));
        else if (rechner) _octo.Zeige(false, $"Unter {_adresse} antwortet ein Rechner, aber kein bereites OctoPrint. Vielleicht startet es gerade noch. Sonst prüfe die Adresse im Tab „Assistent“.", NochEinmal);
        else _octo.Zeige(false, $"Unter {_adresse} antwortet kein OctoPrint. Hast du OctoPrint schon?", ("Ja", Hilfe), ("Nein", KeinOctoPrint));
    }

    private (string, Action) NochEinmal => ("Noch einmal suchen", async () => await OctoPrintSuchenAsync());

    private void Hilfe() => _octo.Zeige(false,
        "• Ist der Raspberry Pi eingeschaltet? Nach dem Einschalten braucht er ein bis zwei Minuten.\n" +
        "• Sind Pi und PC im selben Netzwerk?\n" +
        $"• Öffnet dein Browser OctoPrint unter {_adresse}? Oft hilft die IP-Adresse statt des Namens, zum Beispiel http://192.168.178.50. Sie steht in der Geräteliste deines Routers. Trage sie im Tab „Assistent“ ein und klicke auf „Verbinden“.",
        NochEinmal, ("Im Browser öffnen", () => _oeffnen(OctoPrintClient.BasisAdresse(_adresse).ToString())));

    private void KeinOctoPrint() => _octo.Zeige(false,
        "OctoPrint ist kostenlos und läuft meist auf einem Raspberry Pi, der per USB am Drucker hängt. Möchtest du eine Anleitung für die Installation? Druckdateien prüfen kannst du auch ohne OctoPrint.",
        ("Anleitung öffnen", () => _oeffnen(Anleitung)), NochEinmal);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _ende.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Überschrift mit Haken, ein Absatz und dazu passende Knöpfe.</summary>
    private sealed class Abschnitt : GroupBox
    {
        private readonly string _name;
        private readonly Label _text = new() { AutoSize = true, MaximumSize = new Size(530, 0), Margin = new Padding(3, 3, 3, 6) };
        private readonly FlowLayoutPanel _knoepfe = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
        public bool Bereit { get; private set; }

        public Abschnitt(string name)
        {
            Text = _name = name;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            MinimumSize = new Size(560, 0);
            var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Location = new Point(10, 24) };
            t.Controls.Add(_text);
            t.Controls.Add(_knoepfe);
            Controls.Add(t);
        }

        public void Arbeitet(string text) { Setze(_name, text, []); Bereit = false; }
        public void Zeige(bool fertig, string text, params (string Text, Action Klick)[] knoepfe) { Setze((fertig ? "✓ " : "") + _name, text, knoepfe); Bereit = true; }

        private void Setze(string titel, string text, (string Text, Action Klick)[] knoepfe)
        {
            if (Text == titel && _text.Text == text && _knoepfe.Controls.Count == knoepfe.Length) return;
            Text = titel;
            _text.Text = text;
            var alt = _knoepfe.Controls.Cast<Control>().ToList();
            _knoepfe.Controls.Clear();
            foreach (var (beschriftung, klick) in knoepfe)
            {
                var b = new Button { Text = beschriftung, AutoSize = true };
                b.Click += (_, _) => klick();
                _knoepfe.Controls.Add(b);
            }
            // Der Klick, der hierher führt, läuft noch auf einem dieser Knöpfe.
            if (IsHandleCreated) BeginInvoke(() => alt.ForEach(a => a.Dispose()));
        }
    }
}
