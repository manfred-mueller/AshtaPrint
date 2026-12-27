using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Bauraum und Höchsttemperaturen eines Druckers, der nicht in der Liste steht.</summary>
internal sealed class DruckerDialog : Form
{
    private readonly TextBox _name = new() { Width = 200, MaxLength = 60 };
    private readonly NumericUpDown _breite = Zahl(50, 1000), _tiefe = Zahl(50, 1000), _hoehe = Zahl(50, 1000), _duese = Zahl(180, 500), _bett = Zahl(40, 200);

    public Drucker Ergebnis => new(_name.Text.Trim(), (double)_breite.Value, (double)_tiefe.Value, (double)_hoehe.Value, (double)_duese.Value, (double)_bett.Value);

    public DruckerDialog(Drucker d)
    {
        Text = "Eigener Drucker";
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Location = new Point(12, 12) };
        var hinweis = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 3, 3, 10), Text = "Die Werte stehen im Handbuch deines Druckers. Reicht ein PTFE-Schlauch bis an die Düse, trag für sie höchstens 240 °C ein." };
        t.Controls.Add(hinweis);
        t.SetColumnSpan(hinweis, 2);
        void Zeile(string text, Control c)
        {
            t.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left });
            t.Controls.Add(c);
        }
        Zeile("Name:", _name);
        Zeile("Breite (X) in mm:", _breite);
        Zeile("Tiefe (Y) in mm:", _tiefe);
        Zeile("Höhe (Z) in mm:", _hoehe);
        Zeile("Düse höchstens in °C:", _duese);
        Zeile("Bett höchstens in °C:", _bett);

        var ok = new Button { Text = "Speichern", AutoSize = true, DialogResult = DialogResult.OK };
        var abbrechen = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        // Namen der Vorgaben bleiben frei, sonst stünden zwei gleiche Einträge in der Liste.
        void Pruefen() => ok.Enabled = _name.Text.Trim() is { Length: > 0 } n && !Drucker.Vorgaben.Any(v => string.Equals(v.Name, n, StringComparison.OrdinalIgnoreCase));
        _name.TextChanged += (_, _) => Pruefen();
        var knoepfe = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
        knoepfe.Controls.AddRange([ok, abbrechen]);
        t.Controls.Add(knoepfe);
        t.SetColumnSpan(knoepfe, 2);
        Controls.Add(t);
        AcceptButton = ok;
        CancelButton = abbrechen;

        _name.Text = d.Name;
        Setze(_breite, d.Breite);
        Setze(_tiefe, d.Tiefe);
        Setze(_hoehe, d.Hoehe);
        Setze(_duese, d.DueseGrenze);
        Setze(_bett, d.BettGrenze ?? 100);
        Pruefen();
    }

    private static NumericUpDown Zahl(int von, int bis) => new() { Minimum = von, Maximum = bis, Width = 90 };
    private static void Setze(NumericUpDown n, double wert) => n.Value = Math.Clamp((decimal)wert, n.Minimum, n.Maximum);
}
