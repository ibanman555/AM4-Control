using System.Runtime.InteropServices;
using Windows.Devices.Midi;
internal static class Compatibility
{
    [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern IntPtr OpenSCManager(string machine,string database,uint access);
    [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern IntPtr OpenService(IntPtr manager,string name,uint access);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool QueryServiceStatus(IntPtr service,out Status status);
    [DllImport("advapi32.dll")]
    static extern bool CloseServiceHandle(IntPtr handle);
    [StructLayout(LayoutKind.Sequential)]
    struct Status { public uint type,state,accepted,win32,service,checkpoint,hint; }
    internal static string MidiService()
    {
        var manager=OpenSCManager(null,null,1);
        if(manager==IntPtr.Zero)return "query error "+Marshal.GetLastWin32Error();
        try{
            var handle=OpenService(manager,"MidiSrv",4); // SERVICE_QUERY_STATUS only
            if(handle==IntPtr.Zero)return "unavailable "+Marshal.GetLastWin32Error();
            try {
                if(!QueryServiceStatus(handle,out Status s))return "query error "+Marshal.GetLastWin32Error();
                return s.state==4?"running":"service state "+s.state;
            }finally{CloseServiceHandle(handle);}
        }finally{CloseServiceHandle(manager);}
    }
    // Verify a second pair opens without sending anything. This alone cannot
    // prove which ports another client chose or that it accepted a reply.
    internal static async Task CheckShared(string i,string o){
        using var read=await MidiInPort.FromIdAsync(i) ?? throw new IOException("Second input unavailable");
        using var write=await MidiOutPort.FromIdAsync(o) ?? throw new IOException("Second output unavailable");
    }
}
