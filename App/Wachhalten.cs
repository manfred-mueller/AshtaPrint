using System.Runtime.InteropServices;

namespace AshtaPrint;

/// <summary>Verhindert, dass der PC einschläft, solange AshtaPrint noch etwas ausschalten soll. Der Bildschirm darf ausgehen.</summary>
internal static class Wachhalten
{
    /// <summary>Gilt für den aufrufenden Thread, deshalb immer aus der Oberfläche aufrufen.</summary>
    public static void Setze(bool an) => SetThreadExecutionState(0x80000000 | (an ? 1u : 0));   // ES_CONTINUOUS | ES_SYSTEM_REQUIRED

    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint zustand);
}
