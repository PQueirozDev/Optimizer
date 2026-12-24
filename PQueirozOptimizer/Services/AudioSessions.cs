using System.Runtime.InteropServices;

namespace PQueirozOptimizer.Services;

/// <summary>Processos com som ou microfone em uso agora (Core Audio, só leitura): música, chamada, vídeo.</summary>
internal static class AudioSessions
{
    public static IReadOnlySet<int> ActiveProcesses()
    {
        var result = new HashSet<int>();
        object? enumeratorObject = null;
        try
        {
            enumeratorObject = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!);
            var enumerator = (IMMDeviceEnumerator)enumeratorObject!;
            if (enumerator.EnumAudioEndpoints(2 /* saída e entrada */, 1 /* ativos */, out var devices) != 0) return result;
            devices.GetCount(out var count);
            for (var i = 0; i < count; i++) if (devices.Item(i, out var device) == 0) { Read(device, result); Marshal.ReleaseComObject(device); }
            Marshal.ReleaseComObject(devices);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException) { } // sem áudio neste PC
        finally { if (enumeratorObject is not null) Marshal.ReleaseComObject(enumeratorObject); }
        return result;
    }

    private static void Read(IMMDevice device, HashSet<int> result)
    {
        var iid = typeof(IAudioSessionManager2).GUID;
        if (device.Activate(ref iid, 23, IntPtr.Zero, out var instance) != 0) return;
        var manager = (IAudioSessionManager2)instance;
        if (manager.GetSessionEnumerator(out var sessions) == 0)
        {
            sessions.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var session) != 0) continue;
                if (session is IAudioSessionControl2 control && control.GetState(out var state) == 0 && state == 1 && control.GetProcessId(out var pid) >= 0 && pid != 0) result.Add((int)pid);
                Marshal.ReleaseComObject(session);
            }
            Marshal.ReleaseComObject(sessions);
        }
        Marshal.ReleaseComObject(instance);
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices); }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int index, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance); }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr id, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr id, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session); }

    // A ordem dos métodos é a da interface nativa: IAudioSessionControl (9) e depois IAudioSessionControl2
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(IntPtr group, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
    }
}
