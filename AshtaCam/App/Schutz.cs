using System.Security.Cryptography;
using System.Text;
using AshtaCam.Kern;

namespace AshtaCam;

/// <summary>Passwörter der Kameras kann nur dieses Windows-Konto lesen (DPAPI).</summary>
internal sealed class Schutz : ISchutz
{
    private static readonly byte[] Zusatz = Encoding.UTF8.GetBytes("AshtaCam.Kamera.v1");

    public string Schuetzen(string klartext) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(klartext), Zusatz, DataProtectionScope.CurrentUser));

    public string? Oeffnen(string geschuetzt)
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(geschuetzt), Zusatz, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}
