using System.Drawing.Drawing2D;
using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Zeigt ein Kamerabild, in dem sich mit der Maus Bereiche aufziehen lassen.</summary>
internal sealed class BereichBild : Control
{
    private Bitmap? _bild;
    private Point? _start;
    private Point _jetzt;

    public Bereich? Zuschnitt { get; private set; }
    public IReadOnlyList<Bereich> Verdeckt { get; private set; } = [];
    public event Action<Bereich>? Gezogen;

    public BereichBild()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(40, 40, 40);
        ForeColor = Color.Gainsboro;
    }

    /// <summary>Das Bild gehört weiter dem Aufrufer.</summary>
    public void Zeige(Bitmap? bild, KameraEinstellung k)
    {
        (_bild, Zuschnitt, Verdeckt, _start) = (bild, k.Zuschnitt, k.Verdeckt, null);
        Cursor = bild is null ? Cursors.Default : Cursors.Cross;
        Invalidate();
    }

    private RectangleF Flaeche()
    {
        if (_bild is null || Width < 2 || Height < 2) return RectangleF.Empty;
        float f = Math.Min((float)Width / _bild.Width, (float)Height / _bild.Height), b = _bild.Width * f, h = _bild.Height * f;
        return new((Width - b) / 2, (Height - h) / 2, b, h);
    }

    private static RectangleF Im(RectangleF r, Bereich b) =>
        new((float)(r.X + b.X * r.Width), (float)(r.Y + b.Y * r.Height), (float)(b.Breite * r.Width), (float)(b.Hoehe * r.Height));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_bild is null)
        {
            TextRenderer.DrawText(g, "Hole ein Testbild, dann kannst du hier Bereiche aufziehen.", Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        var r = Flaeche();
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(_bild, r);
        foreach (var v in Verdeckt)
        {
            var q = Im(r, v);
            g.FillRectangle(Brushes.Black, q);
            g.DrawRectangle(Pens.Gray, q.X, q.Y, q.Width, q.Height);
        }
        if (Zuschnitt is { } z)
        {
            var q = Im(r, z);
            using var weg = new Region(r);
            weg.Exclude(q);
            using var schatten = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
            g.FillRegion(schatten, weg);
            using var rand = new Pen(Color.Orange, 2);
            g.DrawRectangle(rand, q.X, q.Y, q.Width, q.Height);
        }
        if (_start is { } s)
        {
            using var stift = new Pen(Color.White, 1) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(stift, Math.Min(s.X, _jetzt.X), Math.Min(s.Y, _jetzt.Y), Math.Abs(s.X - _jetzt.X), Math.Abs(s.Y - _jetzt.Y));
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_bild is null || e.Button != MouseButtons.Left) return;
        _start = _jetzt = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_start is null) return;
        _jetzt = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_start is not { } s || e.Button != MouseButtons.Left) return;
        _start = null;
        Invalidate();
        var r = Flaeche();
        if (Bereich.Aus((s.X - r.X) / r.Width, (s.Y - r.Y) / r.Height, (e.X - r.X) / r.Width, (e.Y - r.Y) / r.Height) is { } b) Gezogen?.Invoke(b);
    }
}
