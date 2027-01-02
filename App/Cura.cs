using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.Win32;

namespace AshtaPrint;

/// <summary>Findet das installierte Cura und den Stand der Erweiterung darin. Liest nur, installiert wird allein mit WinGet nach einem Klick.</summary>
internal static class Cura
{
    public const string Downloadseite = "https://ultimaker.com/software/ultimaker-cura/";
    public static readonly string Paket = Path.Combine(AppContext.BaseDirectory, "Cura", "AshtaPrint.curapackage");
    /// <summary>Älteres Cura kann die Erweiterung nicht laden.</summary>
    public static readonly Version Mindestens = new(5, 0);

    /// <summary>Die neueste installierte Version oder null. Cura trägt sich je nach Setup verschieden ein, der Name beginnt aber immer gleich.</summary>
    public static Version? Installiert()
    {
        Version? beste = null;
        foreach (var (wurzel, sicht) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var basis = RegistryKey.OpenBaseKey(wurzel, sicht);
            using var liste = basis.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var name in liste?.GetSubKeyNames() ?? [])
            {
                using var k = liste!.OpenSubKey(name);
                if (k?.GetValue("DisplayName") is not string titel || !titel.StartsWith("UltiMaker Cura", StringComparison.OrdinalIgnoreCase)) continue;
                // „5.14.1“, bei Vorabversionen auch „5.14.0-beta.1“
                var text = (k.GetValue("DisplayVersion") as string ?? titel["UltiMaker Cura".Length..]).Trim().Split('-', '+')[0];
                if (Version.TryParse(text, out var v) && (beste is null || v > beste)) beste = v;
            }
        }
        return beste;
    }

    public static ErweiterungsStand Erweiterung(Version cura)
    {
        try
        {
            var liste = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cura", $"{cura.Major}.{cura.Minor}", "packages.json");
            if (!File.Exists(liste)) return ErweiterungsStand.Fehlt;
            using var paket = File.OpenRead(Paket);
            return CuraErweiterung.Stand(File.ReadAllText(liste), CuraErweiterung.VersionLesen(paket) ?? new Version(0, 0));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return ErweiterungsStand.Fehlt; }
    }

    /// <summary>
    /// Zeigt Cura englische Namen? Cura speichert die Sprache nur, wenn sie dort gewählt wurde, sonst folgt es Windows.
    /// Ohne Cura gelten die deutschen Namen.
    /// </summary>
    public static bool Englisch()
    {
        try
        {
            var ordner = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cura"));
            if (!ordner.Exists) return false;
            var datei = ordner.EnumerateDirectories().Select(o => (Version: Version.TryParse(o.Name, out var v) ? v : null, Pfad: Path.Combine(o.FullName, "cura.cfg")))
                .Where(o => o.Version is not null && File.Exists(o.Pfad)).OrderByDescending(o => o.Version).Select(o => o.Pfad).FirstOrDefault();
            return datei is not null && !(CuraErweiterung.Sprache(File.ReadLines(datei)) ?? System.Globalization.CultureInfo.InstalledUICulture.Name).StartsWith("de", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Installiert Cura mit WinGet in einem sichtbaren Fenster. False, wenn es WinGet nicht gibt oder es nicht geklappt hat.</summary>
    public static async Task<bool> InstallierenAsync(CancellationToken ct)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget.exe", "install --id Ultimaker.Cura --exact --source winget") { UseShellExecute = true });
            if (p is null) return false;
            await p.WaitForExitAsync(ct);
            return p.ExitCode == 0;
        }
        catch (Win32Exception) { return false; }
    }
}
