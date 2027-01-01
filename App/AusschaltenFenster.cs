using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Zeigt den Ablauf von „Alles ausschalten“ und hält ihn auf Wunsch an.</summary>
internal sealed class AusschaltenFenster : Form
{
    private readonly Label _jetzt = new() { Dock = DockStyle.Fill, AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(3, 3, 3, 10) };
    private readonly ListBox _verlauf = new() { Dock = DockStyle.Fill, IntegralHeight = false, SelectionMode = SelectionMode.None };
    private readonly Button _knopf = new() { Text = "Anhalten", AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly CancellationTokenSource _halt;
    private readonly Func<CancellationToken, Task<(Ausschalter Ablauf, IDisposable? Shelly)>> _vorbereiten;
    private readonly bool _nachDruck, _ohneDrucker;
    private Ausschalter? _ablauf;

    public event Action? Beendet;
    public bool Laeuft { get; private set; } = true;

    public AusschaltenFenster(Func<CancellationToken, Task<(Ausschalter, IDisposable?)>> vorbereiten, bool nachDruck, bool ohneDrucker, CancellationToken ende)
    {
        (_vorbereiten, _nachDruck, _ohneDrucker, _halt) = (vorbereiten, nachDruck, ohneDrucker, CancellationTokenSource.CreateLinkedTokenSource(ende));
        Text = "Alles ausschalten";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(540, 300);
        MinimumSize = new Size(480, 280);
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        Padding = new Padding(12);
        _jetzt.Font = new Font(Font.FontFamily, 11, FontStyle.Bold);
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(_jetzt, 0, 0);
        t.Controls.Add(_verlauf, 0, 1);
        t.Controls.Add(_knopf, 0, 2);
        Controls.Add(t);
        CancelButton = _knopf;
        _knopf.Click += (_, _) => { if (Laeuft) _halt.Cancel(); else Close(); };
        FormClosing += (_, a) => { if (Laeuft && a.CloseReason == CloseReason.UserClosing) { a.Cancel = true; _halt.Cancel(); } };
        Shown += async (_, _) => await LaufenAsync();
        Disposed += (_, _) => _jetzt.Font.Dispose();
    }

    private void Melde(string text)
    {
        if (IsDisposed) return;
        _jetzt.Text = text;
        // Temperaturen laufen oben durch, im Verlauf stünden sie sonst dutzendfach.
        if (_verlauf.Items.Count > 0 && Anfang(_verlauf.Items[^1]!.ToString()![7..]) == Anfang(text)) _verlauf.Items.RemoveAt(_verlauf.Items.Count - 1);
        _verlauf.Items.Add($"{DateTime.Now:HH:mm}  {text.Split('\n')[0]}");
        _verlauf.TopIndex = _verlauf.Items.Count - 1;
        static string Anfang(string s) => s.Split(':', '.')[0].TrimEnd("0123456789 …".ToCharArray());
    }

    private async Task LaufenAsync()
    {
        var ct = _halt.Token;
        IDisposable? shelly = null;
        try
        {
            if (_nachDruck)
                for (int s = 60; s > 0; s--)
                {
                    _jetzt.Text = $"Der Druck ist fertig. In {s} Sekunden schaltet AshtaPrint alles aus.";
                    await Task.Delay(1000, ct);
                }
            (_ablauf, shelly) = await _vorbereiten(ct);
            var fertig = await _ablauf.LaufenAsync(Melde, _ohneDrucker, ct);
            Ende(fertig);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Ende(_ablauf?.PiFaehrtHerunter == true
                ? "Angehalten. Der Pi fährt trotzdem herunter, das lässt sich nicht mehr stoppen. An den Steckdosen macht AshtaPrint nichts mehr."
                : "Angehalten. Der Pi und die Steckdosen bleiben an.");
        }
        catch (Exception ex) { Ende("Angehalten. " + Klartext.Fuer(ex)); }
        finally { shelly?.Dispose(); }
    }

    private void Ende(string text)
    {
        Laeuft = false;
        Beendet?.Invoke();
        if (IsDisposed) return;
        Melde(text);
        _knopf.Text = "Schließen";
        Activate();
    }
}
