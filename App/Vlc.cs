using System.ComponentModel;
using System.Diagnostics;
using AshtaPrint.Kern;
using Microsoft.Win32;

namespace AshtaPrint;

/// <summary>Zeigt das Livebild einer Kamera im installierten VLC.</summary>
internal static class Vlc
{
    public static void Oeffnen(IWin32Window fenster, KameraEinstellung k)
    {
        try
        {
            var adresse = Kameraabruf.LivebildLesen(k.Livebild);
            if (Finden() is not { } exe)
            {
                Melden(fenster, "VLC ist nicht installiert oder ließ sich nicht finden. Du bekommst es kostenlos unter videolan.org.");
                return;
            }
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, ArgumentList = { adresse.AbsoluteUri } })?.Dispose();
        }
        catch (Exception ex) when (ex is ArgumentException or Win32Exception) { Melden(fenster, "Das Livebild ließ sich nicht öffnen.\n\n" + Klartext.Fuer(ex)); }
    }

    private static string? Finden()
    {
        foreach (var sicht in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, sicht);
            using var k = lm.OpenSubKey(@"SOFTWARE\VideoLAN\VLC");
            if (k?.GetValue("InstallDir") is string ordner && Path.Combine(ordner, "vlc.exe") is var exe && File.Exists(exe)) return exe;
        }
        return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
            .Select(o => Path.Combine(Environment.GetFolderPath(o), "VideoLAN", "VLC", "vlc.exe")).FirstOrDefault(File.Exists);
    }

    private static void Melden(IWin32Window f, string text) => MessageBox.Show(f, text, Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);
}
