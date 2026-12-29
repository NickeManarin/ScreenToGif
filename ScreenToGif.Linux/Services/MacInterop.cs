using System.Runtime.InteropServices;

namespace ScreenToGif.Linux.Services;

/// <summary>The few Objective-C runtime calls the macOS services share.</summary>
internal static class MacInterop
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)]
    internal record struct CGPoint(double X, double Y);

    [StructLayout(LayoutKind.Sequential)]
    internal record struct CGRect(double X, double Y, double Width, double Height);

    internal static nint Class(string name) => objc_getClass(name);
    internal static nint Send(nint target, string selector) => Send(target, sel_registerName(selector));
    internal static nint Send(nint target, string selector, nint a) => Send(target, sel_registerName(selector), a);
    internal static nint Send(nint target, string selector, nint a, nint b, nint c) =>
        Send(target, sel_registerName(selector), a, b, c);
    internal static void Send(nint target, string selector, CGRect a) => Send(target, sel_registerName(selector), a);

    [DllImport(ObjC)]
    internal static extern nint objc_autoreleasePoolPush();
    [DllImport(ObjC)]
    internal static extern void objc_autoreleasePoolPop(nint pool);
    [DllImport(ObjC)]
    private static extern nint objc_getClass(string name);
    [DllImport(ObjC)]
    private static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector, nint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector, nint a, nint b, nint c);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void Send(nint target, nint selector, CGRect a);
}
