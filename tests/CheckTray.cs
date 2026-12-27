using System;
using System.Windows.Forms;
using CodexDigits;

internal class CheckTray
{
    [STAThread]
    static int Main()
    {
        var box=Tray.Bounds();
        var screen = Screen.PrimaryScreen;
        Console.WriteLine("Codex Digits: " + box);
        Console.WriteLine("Display: " + screen.Bounds + ", work area: " + screen.WorkingArea);
        var onBar=!box.IsEmpty && screen.Bounds.IntersectsWith(box)
            && box.Top >= screen.WorkingArea.Bottom-1 && box.Bottom <= screen.Bounds.Bottom+1;
        Console.WriteLine("Inside bottom taskbar: " + onBar);
        return onBar ? 0 : 1;
    }
}
