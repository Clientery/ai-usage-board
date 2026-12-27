using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Net.NetworkInformation;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

internal sealed class Sensors:IDisposable {
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem s);
    [StructLayout(LayoutKind.Sequential)]
    struct Mem {
        public uint size,load;
        public ulong total,avail,page,freePage,virt,freeVirt,extended;
    }
    ulong lastIdle,lastTime;
    public double cpu=double.NaN, ram=double.NaN, ramMax=double.NaN, vramMax=double.NaN;
    public double gpu=double.NaN, vram=double.NaN, cpuTemp=double.NaN, gpuTemp=double.NaN;
    public double cpuClock=double.NaN, gpuClock=double.NaN, cpuW=double.NaN, gpuW=double.NaN, rpm=double.NaN;
    public double down=double.NaN, up=double.NaN;
    public string cpuName="处理器",gpuName="独立显卡";
    public bool live;
    public readonly Queue<float> cpuLine=new Queue<float>(),gpuLine=new Queue<float>();
    MemoryMappedFile shared;
    MemoryMappedViewAccessor view;
    Dictionary<string,long> offsets=new Dictionary<string,long>();
    long retryAt;
    int header,count,stride;
    NetworkInterface[] nics;
    long lastRx,lastTx,lastNet,refreshNic;
    Stopwatch clock=Stopwatch.StartNew();
    const double GiB=1073741824.0;

    public Sensors() {
        try {
            string model=Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",""));
            model=System.Text.RegularExpressions.Regex.Replace(model,@"\s+\d+-Core Processor.*$","").Replace("AMD ","").Replace("(R)","").Replace("(TM)","").Trim();
            if(model.Length>0)cpuName=model;
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")){
                foreach(string k in key.GetSubKeyNames()){
                    int num;
                    if(!int.TryParse(k,out num)) continue;
                    using(var device=key.OpenSubKey(k)) {
                        if(device==null)continue;
                        string name=Convert.ToString(device.GetValue("DriverDesc",""));
                        if(!name.Contains("Radeon") && !name.Contains("NVIDIA")) continue;
                        double v=Convert.ToDouble(device.GetValue("HardwareInformation.qwMemorySize",0L))/GiB;
                        if(v>0 && (double.IsNaN(vramMax) || v>vramMax)){
                            vramMax=v;
                            gpuName=name.Replace("AMD ","").Replace("NVIDIA ","");
                        }
                    }
                }
            }
        }catch{}
    }
    // 使用微星已导出的硬件监控数据。仅打开只读视图，未运行时绝不主动启动。
    void Release(){
        if(view!=null){view.Dispose();view=null;}
        if(shared!=null){shared.Dispose();shared=null;}
        offsets.Clear();live=false;
    }
    void Connect(){
        shared=MemoryMappedFile.OpenExisting("MAHMSharedMemory",MemoryMappedFileRights.Read);
        view=shared.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read);
        if(view.Capacity<32 || view.ReadInt32(0)!=0x4d41484d)throw new InvalidOperationException();
        header=view.ReadInt32(8);count=view.ReadInt32(12);stride=view.ReadInt32(16);
        if(header<24 || count<1 || count>4096 || stride<1324 || header+(long)stride*count>view.Capacity)throw new InvalidOperationException();
        byte[] b=new byte[64];
        for(int i=0;i<count;i++){
            long off=header+(long)stride*i;
            view.ReadArray<byte>(off,b,0,b.Length);
            int end=Array.IndexOf(b,(byte)0);
            if(end<0)continue;
            string s=Encoding.ASCII.GetString(b,0,end);
            switch(s) {
                case "GPU temperature":case "CPU temperature":case "GPU usage":case "Memory usage":
                case "Core clock":case "CPU clock":case "CPU power":case "Power":case "Fan tachometer":
                    if(!offsets.ContainsKey(s))offsets[s]=off+1300;
                    break;
            }
        }
    }
    double Read(string key,double max) {
        long addr;
        if(!offsets.TryGetValue(key,out addr))return double.NaN;
        float f=view.ReadSingle(addr);
        return f>=0 && f<=max?f:double.NaN;
    }
    void ReadHardware() {
        live=false;
        cpuTemp=gpuTemp=gpu=vram=cpuClock=gpuClock=cpuW=gpuW=rpm=double.NaN;
        if(clock.ElapsedMilliseconds<retryAt)return;
        try{
            if(view==null)Connect();
            if(view.ReadInt32(0)!=0x4d41484d || view.ReadInt32(8)!=header || view.ReadInt32(12)!=count || view.ReadInt32(16)!=stride ||
               Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds()-(long)view.ReadUInt32(20))>15)throw new InvalidOperationException();
            cpuTemp=Read("CPU temperature",160);gpuTemp=Read("GPU temperature",160);
            gpu=Read("GPU usage",100);vram=Read("Memory usage",1048576)/1024.0;
            cpuClock=Read("CPU clock",20000);gpuClock=Read("Core clock",20000);
            cpuW=Read("CPU power",2000);gpuW=Read("Power",2000);rpm=Read("Fan tachometer",30000);
            live=true;
        }catch{Release();retryAt=clock.ElapsedMilliseconds+30000;}
    }
    void Network(){
        long now=clock.ElapsedMilliseconds;
        try{
            if(nics==null||now>=refreshNic){
                var list=new List<NetworkInterface>();
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                    if(nic.OperationalStatus!=OperationalStatus.Up)continue;
                    if(nic.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211 && nic.NetworkInterfaceType!=NetworkInterfaceType.Ethernet)continue;
                    if(nic.Description.IndexOf("virtual",StringComparison.OrdinalIgnoreCase)>=0)continue;
                    list.Add(nic);
                }
                nics=list.ToArray();refreshNic=now+60000;
            }
            long rx=0,tx=0;
            foreach(var nic in nics){var s=nic.GetIPv4Statistics();rx+=s.BytesReceived;tx+=s.BytesSent;}
            if(lastNet>0 && now>lastNet && rx>=lastRx && tx>=lastTx && now-lastNet<=10000){
                down=(rx-lastRx)*1000.0/(now-lastNet);up=(tx-lastTx)*1000.0/(now-lastNet);
            } else down=up=double.NaN;
            lastRx=rx;lastTx=tx;lastNet=now;
        }catch{nics=null;lastNet=0;down=up=double.NaN;}
    }
    static void Record(Queue<float> q,double n){
        if(q.Count>=31)q.Dequeue();
        q.Enqueue((float)n);
    }
    public void Tick(){
        ulong idle,kernel,user;
        if(GetSystemTimes(out idle,out kernel,out user)){
            ulong all=kernel+user;
            if(lastTime>0 && all>lastTime && idle>=lastIdle)
                cpu=Math.Min(100,Math.Max(0,100.0*(1.0-(idle-lastIdle)/(double)(all-lastTime))));
            lastTime=all;lastIdle=idle;
        }
        var mem=new Mem();mem.size=(uint)Marshal.SizeOf(typeof(Mem));
        if(GlobalMemoryStatusEx(ref mem)){
            ram=(mem.total-mem.avail)/GiB;ramMax=mem.total/GiB;
        }
        ReadHardware();Network();
        Record(cpuLine,cpu);Record(gpuLine,gpu);
    }
    public void Dispose(){Release();}
}
