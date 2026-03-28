using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClaudeUsageTaskbar.Helpers;

public static class AppBarHelper
{
    private const int ABM_NEW = 0x00;
    private const int ABM_REMOVE = 0x01;
    private const int ABM_QUERYPOS = 0x02;
    private const int ABM_SETPOS = 0x03;
    private const int ABE_LEFT = 0;
    private const int ABE_TOP = 1;
    private const int ABE_RIGHT = 2;
    private const int ABE_BOTTOM = 3;

    private const int WM_ACTIVATE = 0x0006;
    private const int WM_WINDOWPOSCHANGED = 0x0047;

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public int lParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [DllImport("shell32.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern uint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private static uint _callbackMsg;
    private static bool _registered;

    public static void Register(Window window, double desiredWidth, bool dockLeft = false)
    {
        var hwndSource = (HwndSource)PresentationSource.FromVisual(window);
        if (hwndSource == null) return;

        var hwnd = hwndSource.Handle;
        var abd = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = hwnd,
        };

        _callbackMsg = RegisterWindowMessage("ClaudeUsageTaskbarAppBar");
        abd.uCallbackMessage = _callbackMsg;

        SHAppBarMessage(ABM_NEW, ref abd);
        _registered = true;

        SetPosition(window, desiredWidth, dockLeft);
    }

    public static void SetPosition(Window window, double desiredWidth, bool dockLeft = false)
    {
        if (!_registered) return;

        var hwndSource = (HwndSource)PresentationSource.FromVisual(window);
        if (hwndSource == null) return;

        var hwnd = hwndSource.Handle;
        var dpi = hwndSource.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var widthPx = (int)(desiredWidth * dpi);
        var heightPx = (int)(48 * dpi);

        // Use Win32 to get the primary monitor's full dimensions in pixels
        int screenWidthPx = GetSystemMetrics(SM_CXSCREEN);
        int screenHeightPx = GetSystemMetrics(SM_CYSCREEN);

        var abd = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = hwnd,
            uEdge = dockLeft ? (uint)ABE_LEFT : (uint)ABE_RIGHT,
            rc = dockLeft
                ? new RECT
                {
                    Left = 0,
                    Top = screenHeightPx - heightPx,
                    Right = widthPx,
                    Bottom = screenHeightPx,
                }
                : new RECT
                {
                    Left = screenWidthPx - widthPx,
                    Top = screenHeightPx - heightPx,
                    Right = screenWidthPx,
                    Bottom = screenHeightPx,
                },
        };

        SHAppBarMessage(ABM_QUERYPOS, ref abd);
        SHAppBarMessage(ABM_SETPOS, ref abd);

        window.Left = abd.rc.Left / dpi;
        window.Top = abd.rc.Top / dpi;
        window.Width = (abd.rc.Right - abd.rc.Left) / dpi;
        window.Height = (abd.rc.Bottom - abd.rc.Top) / dpi;
    }

    public static void Unregister(Window window)
    {
        if (!_registered) return;

        var hwndSource = (HwndSource)PresentationSource.FromVisual(window);
        if (hwndSource == null) return;

        var abd = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = hwndSource.Handle,
        };

        SHAppBarMessage(ABM_REMOVE, ref abd);
        _registered = false;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);
}
