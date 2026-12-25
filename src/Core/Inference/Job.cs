using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace Jarvis;

// Windows termina los procesos de este grupo al cerrar el último identificador.
internal sealed class WorkerJob : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Limits
    {
        public long PerProcessUserTime,PerJobUserTime;
        public uint Flags;
        public nuint MinWorking,MaxWorking;
        public uint ProcessLimit;
        public nuint Affinity;
        public uint PriorityClass,SchedulingClass;
        public ulong Reads,Writes,Other,ReadBytes,WrittenBytes,OtherBytes;
        public nuint ProcessMemory,JobMemory,PeakProcess,PeakJob;
    }
    [DllImport("kernel32.dll",SetLastError=true)]static extern SafeFileHandle CreateJobObject(nint attr,nint name);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(SafeFileHandle h,int info,ref Limits limits,int size);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(SafeFileHandle h,nint process);
    readonly SafeFileHandle handle=CreateJobObject(0,0);
    public WorkerJob()
    {
        var limits=new Limits{Flags=0x2000};
        if(handle.IsInvalid||!SetInformationJobObject(handle,9,ref limits,Marshal.SizeOf<Limits>()))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Add(System.Diagnostics.Process process)
    {
        if(!AssignProcessToJobObject(handle,process.Handle))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Dispose()=>handle.Dispose();
}
