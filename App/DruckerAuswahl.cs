using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Alle bekannten Drucker nach Hersteller, mit Suchfeld.</summary>
internal sealed class DruckerAuswahl : Form
{
    private readonly TextBox _suche = new() { Dock = DockStyle.Fill, PlaceholderText = "Suchen, zum Beispiel „ender 3“" };
    private readonly ListView _liste = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowGroups = true,
    };
    private readonly Label _leer = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 6, 3, 6) };
    private readonly Button _ok = new() { Text = "Übernehmen", AutoSize = true, DialogResult = DialogResult.OK };
    private readonly Drucker _bisher;
    private readonly Drucker? _eigener;

    public Drucker Ergebnis => _liste.SelectedItems.Count > 0 ? (Drucker)_liste.SelectedItems[0].Tag! : _bisher;

    public DruckerAuswahl(Drucker bisher, Drucker? eigener)
    {
        _bisher = bisher;
        _eigener = eigener;
        Text = "Drucker wählen";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(640, 560);
        MinimumSize = new Size(480, 360);
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);

        _liste.Columns.Add("Modell", 230);
        _liste.Columns.Add("Bauraum in mm", 140);
        _liste.Columns.Add("Düse bis", 90);
        _liste.Columns.Add("Bett bis", 90);

        var abbrechen = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        var knoepfe = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 6, 0, 0) };
        knoepfe.Controls.AddRange([_ok, abbrechen]);
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(_suche, 0, 0);
        t.Controls.Add(_liste, 0, 1);
        t.Controls.Add(_leer, 0, 2);
        t.Controls.Add(knoepfe, 0, 3);
        Controls.Add(t);
        AcceptButton = _ok;
        CancelButton = abbrechen;
        ActiveControl = _suche;

        _suche.TextChanged += (_, _) => Fuelle();
        _suche.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Down or Keys.Up) || _liste.Items.Count == 0) return;
            e.Handled = true;
            _liste.Focus();
        };
        _liste.SelectedIndexChanged += (_, _) => _ok.Enabled = _liste.SelectedItems.Count > 0;
        _liste.ItemActivate += (_, _) => { if (_liste.SelectedItems.Count > 0) DialogResult = DialogResult.OK; };
        Load += (_, _) => Fuelle();
    }

    private void Fuelle()
    {
        var treffer = DruckerListe.Suche(_suche.Text).ToList();
        // Eigene Werte gehören nach oben, beim Suchen zählen nur die Vorgaben.
        if (_suche.Text.Trim().Length == 0)
        {
            var eigene = new List<Drucker>();
            if (_eigener is not null) eigene.Add(_eigener);
            if (!Drucker.Vorgaben.Contains(_bisher) && _bisher != _eigener) eigene.Add(_bisher);
            treffer.InsertRange(0, eigene.Select(d => ("Eigene", d)));
        }

        _liste.BeginUpdate();
        _liste.Items.Clear();
        _liste.Groups.Clear();
        foreach (var g in treffer.GroupBy(x => x.Hersteller))
        {
            var gruppe = new ListViewGroup(g.Key);
            _liste.Groups.Add(gruppe);
            foreach (var (_, d) in g)
                _liste.Items.Add(new ListViewItem([d.Name, $"{d.Breite:0} × {d.Tiefe:0} × {d.Hoehe:0}", $"{d.DueseGrenze:0} °C", d.BettGrenze is { } b ? $"{b:0} °C" : "–"], gruppe) { Tag = d });
        }
        var wahl = _liste.Items.Cast<ListViewItem>().FirstOrDefault(i => _bisher.Equals(i.Tag)) ?? (_suche.Text.Length > 0 ? _liste.Items.Cast<ListViewItem>().FirstOrDefault() : null);
        if (wahl is not null) { wahl.Selected = wahl.Focused = true; wahl.EnsureVisible(); }
        _liste.EndUpdate();
        _ok.Enabled = wahl is not null;
        _leer.Text = treffer.Count == 0
            ? "Nicht gefunden. Über „Eigener Drucker …“ im Tab „Assistent“ trägst du seine Werte selbst ein."
            : "Die Temperaturen sind vorsichtige Obergrenzen. Hast du die Düse umgebaut, nimm „Eigener Drucker …“.";
    }
}
