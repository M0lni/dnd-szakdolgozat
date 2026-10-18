using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public static class MapImageFilePicker
{
    private static int pickerOpen;

    // Online callers await this method. On Windows the dialog owns a dedicated
    // STA thread, with no Unity-window owner and no Unity API calls on that thread.
    // Unity's main loop continues servicing Fusion while the user browses files.
    public static Task<string> PickAsync(string title = "Import map image")
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        if (Interlocked.CompareExchange(ref pickerOpen, 1, 0) != 0)
            return Task.FromException<string>(new InvalidOperationException("A file picker is already open."));
        var completion = new TaskCompletionSource<string>();
        try
        {
            var thread = new Thread(() =>
            {
                try { completion.TrySetResult(PickWindows(title)); }
                catch (Exception error) { completion.TrySetException(error); }
                finally { Interlocked.Exchange(ref pickerOpen, 0); }
            });
            thread.IsBackground = true; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }
        catch (Exception error) { Interlocked.Exchange(ref pickerOpen, 0); completion.TrySetException(error); }
        return completion.Task;
#else
        return Task.FromException<string>(new PlatformNotSupportedException("Paste the PNG/JPG file path and press Import path on this platform."));
#endif
    }
    // Retained for existing offline editor tools. Network UI uses PickAsync.
    public static string Pick(string title = "Import map image")
    {
#if UNITY_EDITOR
        return UnityEditor.EditorUtility.OpenFilePanelWithFilters(title, "", new[] { "Images", "png,jpg,jpeg" });
#elif UNITY_STANDALONE_WIN
        return PickWindows(title);
#else
        throw new PlatformNotSupportedException("Paste the PNG/JPG file path and press Import path on this platform.");
#endif
    }
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    private static string PickWindows(string title)
    {
        var dialog = new OpenFileName(); dialog.structSize = Marshal.SizeOf(typeof(OpenFileName));
        dialog.owner = IntPtr.Zero;
        dialog.filter = "Images (*.png;*.jpg;*.jpeg)\0*.png;*.jpg;*.jpeg\0\0";
        dialog.maxFile = 32768; dialog.file = Marshal.AllocHGlobal(dialog.maxFile * 2); Marshal.WriteInt16(dialog.file, 0);
        dialog.title = title; dialog.flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008;
        try
        {
            if (GetOpenFileName(dialog)) return Marshal.PtrToStringUni(dialog.file);
            uint error = CommDlgExtendedError();
            if (error != 0) throw new InvalidOperationException("Windows file dialog failed (0x" + error.ToString("X") + "). Paste the full image path instead.");
            return null;
        }
        finally { Marshal.FreeHGlobal(dialog.file); }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class OpenFileName
    {
        public int structSize; public IntPtr owner, instance;
        public string filter; public IntPtr customFilter; public int maxCustomFilter, filterIndex = 1;
        public IntPtr file; public int maxFile; public IntPtr fileTitle; public int maxFileTitle;
        public string initialDirectory, title; public uint flags; public ushort fileOffset, extensionOffset;
        public string defaultExtension; public IntPtr customData, hook; public string template;
        public IntPtr reserved; public uint reservedValue, flagsEx;
    }
    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetOpenFileName([In, Out] OpenFileName dialog);
    [DllImport("comdlg32.dll")] private static extern uint CommDlgExtendedError();
#endif
}
