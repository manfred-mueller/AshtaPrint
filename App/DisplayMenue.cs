using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Führt aus, was jemand am Drucker im Menü „AshtaPrint“ gewählt hat, und antwortet dort mit einem kurzen Text.</summary>
/// <param name="sichern">Speichert, was im Tab „Tagebuch“ gerade getippt wird, bevor sich die Liste ändert.</param>
/// <param name="ausschalten">Startet „Alles ausschalten“ und liefert die Antwort fürs Display.</param>
internal sealed class DisplayMenue(Func<DruckKontext> kontext, Func<Einstellungen> einstellungen, Tagebuch buch, Action sichern,
    Func<Task<string>> ausschalten, CancellationToken ende)
{
    // Nacheinander, sonst könnten zwei schnelle Tastendrücke zwei Einträge anlegen.
    private readonly SemaphoreSlim _reihe = new(1, 1);
    /// <summary>Der Eintrag, den das Menü zuletzt für diesen Druck benutzt hat. Wer „gut“ und dann „schlecht“ drückt, korrigiert ihn.</summary>
    private (string Datei, string Id)? _zuletzt;
    private bool _druckte;

    /// <summary>Bei jeder Statusabfrage. Mit einem neuen Druck beginnt auch ein neuer Eintrag.</summary>
    public void Status(DruckStatus s)
    {
        bool druckt = s.Zustand is "Starting" or "Printing" or "Pausing" or "Paused" or "Resuming" or "Finishing" or "Cancelling";
        if (druckt && !_druckte) _zuletzt = null;
        _druckte = druckt;
    }

    public async Task AusfuehrenAsync(DisplayBefehl b, Druckerdisplay display)
    {
        string antwort;
        try
        {
            if (b == DisplayBefehl.Ausschalten) antwort = await ausschalten();
            else
            {
                await _reihe.WaitAsync(ende);
                try
                {
                    antwort = b switch
                    {
                        DisplayBefehl.Foto => await FotoAsync(),
                        DisplayBefehl.Gut => await BewertenAsync(Ergebnis.Gut, "Gut eingetragen"),
                        _ => await BewertenAsync(Ergebnis.Misslungen, "Schlecht eingetragen"),
                    };
                }
                finally { _reihe.Release(); }
            }
        }
        catch (OperationCanceledException) when (ende.IsCancellationRequested) { return; }
        catch (Exception) { antwort = b switch { DisplayBefehl.Foto => "Kein Foto", DisplayBefehl.Ausschalten => "Nicht ausgeschaltet", _ => "Nicht gespeichert" }; }
        try { await display.ZeigenAsync(antwort, ende); } catch (OperationCanceledException) { /* AshtaPrint wird beendet. */ }
    }

    private async Task<string> BewertenAsync(Ergebnis r, string antwort)
    {
        var (e, pfad) = await EintragAsync(fuerFoto: false);
        Speichern(e with { Ergebnis = r });
        _ = ErgaenzenAsync(e.Id, pfad);
        return antwort;
    }

    private async Task<string> FotoAsync()
    {
        var k = einstellungen();
        var kamera = k.WeitereKameras.Find(x => x.Id == k.LetzteKamera) ?? k.OctoPrintKamera;
        // Erst das Bild: Ohne Bild soll kein leerer Eintrag entstehen.
        var bild = await Foto.VonKameraAsync(kamera, kontext().Pi, ende);
        var (e, pfad) = await EintragAsync(fuerFoto: true);
        Speichern(e, bild);
        _ = ErgaenzenAsync(e.Id, pfad);
        return "Foto gespeichert";
    }

    /// <summary>Der Eintrag zum laufenden oder letzten Druck, sonst ein neuer. Ein vorhandenes Foto wird nie ersetzt.</summary>
    private async Task<(Eintrag Eintrag, string? PiPfad)> EintragAsync(bool fuerFoto)
    {
        var k = kontext();
        var s = k.Pi is { } pi ? await pi.StatusAsync(ende) : null;
        var datei = s?.Datei ?? "";
        sichern();
        var da = _zuletzt is { } z && z.Datei == datei ? buch.Eintraege.FirstOrDefault(x => x.Id == z.Id) : null;
        da ??= buch.JuengsterOffener(datei, DateTime.Now);
        Eintrag e;
        if (da is null) e = Eintrag.Neu(DateTime.Now, datei, k.Drucker.Name, k.Filament.Name, null);
        else if (fuerFoto && da.HatFoto) e = da with { Id = Guid.NewGuid().ToString("N"), Zeit = DateTime.Now, HatFoto = false, Ergebnis = Ergebnis.Offen, Notiz = "" };
        else e = da;
        _zuletzt = (datei, e.Id);
        return (e, s is { DateiOrt: "local" } ? s.DateiPfad : null);
    }

    private void Speichern(Eintrag e, byte[]? foto = null)
    {
        sichern();
        // Beim Sichern kann gerade eine Notiz dazugekommen sein.
        if (buch.Eintraege.FirstOrDefault(x => x.Id == e.Id) is { } jetzt) e = e with { Notiz = jetzt.Notiz, HatFoto = jetzt.HatFoto };
        buch.Speichern(e, foto);
    }

    /// <summary>Trägt die Einstellungen aus der Druckdatei nach. Der Eintrag steht dann schon, das hier darf scheitern.</summary>
    private async Task ErgaenzenAsync(string id, string? pfad)
    {
        if (pfad is null || kontext().Pi is not { } pi || buch.Eintraege.FirstOrDefault(x => x.Id == id) is not { Einstellungen.Count: 0 }) return;
        try
        {
            if (await Task.Run(() => pi.KleineDateiLesenAsync(pfad, ende), ende) is not { } g) return;
            sichern();
            if (buch.Eintraege.FirstOrDefault(x => x.Id == id) is { } e) buch.Speichern(e with { Einstellungen = KiTexte.EinstellungsZeilen(g) });
        }
        catch (Exception) when (!ende.IsCancellationRequested) { /* Ohne Einstellungen ist der Eintrag auch brauchbar. */ }
    }
}
