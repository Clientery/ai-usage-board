using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

public class Limit {
    public double pct {get;set;}
    public long? reset {get;set;}
    public long at {get;set;}
}
public class Quotas {
    public Limit five {get;set;}
    public Limit week {get;set;}
    public Limit main {get;set;}
    public Limit small {get;set;}
}
public class FlowInfo {
    public long credits {get;set;}
    public long? reset {get;set;}
    public long at {get;set;}
}
public class Channel {
    public string model {get;set;}
    public long thinking {get;set;}
    public long calls {get;set;}
    public long input {get;set;}
    public long output {get;set;}
    public long total {get;set;}
    public long? cached {get;set;}
    public int days {get;set;}
}
public class Used {
    public Channel[] models {get;set;}
    public Channel[] codexModels {get;set;}
    public Channel[] rows {get;set;}
    public int reported {get;set;}
    public long total {get;set;}
}
public class WebMeter {
    public long at {get;set;}
    public Limit five {get;set;}
    public Limit week {get;set;}
}
public class ImportStats {
    public int files {get;set;}
    public int calls {get;set;}
    public int pending {get;set;}
    public int skipped {get;set;}
    public int hit {get;set;}
}
public class Scheduled {
    public string id {get;set;}
    public long at {get;set;}
    public string plan {get;set;}
    public bool limit {get;set;}
    public long? posted {get;set;}
}
public class Announcement {
    public long checkedAt {get;set;}
    public long? latest {get;set;}
    public int? count {get;set;}
    public Scheduled next {get;set;}
}
public class Quota {
    public long at {get;set;}
    public Limit gemini5 {get;set;}
    public Limit geminiWeek {get;set;}
    public Limit claude5 {get;set;}
    public Limit claudeWeek {get;set;}
}
public class Packet {
    public string name {get;set;}
    public string state {get;set;}
    public long at {get;set;}
    public bool available {get;set;}
    public bool stale {get;set;}
    public Quota balance {get;set;}
    public FlowInfo flow {get;set;}
    public Quotas limits {get;set;}
    public Quotas quotas {get;set;}
    public WebMeter mainWeb {get;set;}
    public WebMeter smallWeb {get;set;}
    public ImportStats imported {get;set;}
    public Used[] ranges {get;set;}
    public long input {get;set;}
    public long cached {get;set;}
    public long output {get;set;}
    public long thinking {get;set;}
    public long total {get;set;}
    public long count {get;set;}
    public long success {get;set;}
    public long sent {get;set;}
    public long received {get;set;}
    public long coverage {get;set;}
}
internal class Ledger : IDisposable {
    const string root="http://127.0.0.1:31867";
    public const string Home=root+"/";
    volatile bool closed;
    readonly object gate=new object();
    Process service;
    static HttpWebRequest NewRequest(string path,int timeout){
        var request=(HttpWebRequest)WebRequest.Create(root+path);
        request.Proxy=null;
        request.AllowAutoRedirect=false;
        request.Timeout=timeout;request.ReadWriteTimeout=timeout;
        request.KeepAlive=false;
        return request;
    }
    static bool Ready(){
        try {
            using(var resp=NewRequest("/api/ready",1200).GetResponse())
            using(var r=new StreamReader(resp.GetResponseStream())){
                return r.ReadLine()=="ai-ledger-panel-1";
            }
        }catch{return false;}
    }
    static string ResolveNodeExe(){
        var env=Environment.GetEnvironmentVariable("LEDGER_NODE");
        if(!string.IsNullOrEmpty(env) && File.Exists(env))return env;
        return "node.exe";
    }
    void Ensure(){
        if(Ready())return;
        lock(gate){
            if(closed)return;
            if(service==null || service.HasExited){
                if(service!=null)service.Dispose();
                var start=new ProcessStartInfo(ResolveNodeExe(),"server.js --panel");
                start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
                start.CreateNoWindow=true;
                start.UseShellExecute=false;
                start.RedirectStandardInput=true;
                service=Process.Start(start);
            }
        }
        for(int i=0;i<25 && !closed;i++){
            Thread.Sleep(120);
            if(Ready())return;
        }
        throw new IOException();
    }
    public void Check(Action<Announcement> done){
        ThreadPool.QueueUserWorkItem(delegate{
            Announcement a=null;
            try{
                Ensure();
                if(closed)return;
                var req=NewRequest("/api/notice",24000);
                req.Method="POST";req.ContentLength=0;req.Headers["X-Ledger"]="check-public";
                using(var resp=req.GetResponse())
                using(var reader=new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
                    a=new JavaScriptSerializer().Deserialize<Announcement>(reader.ReadToEnd());
                }
            }catch{}
            if(!closed)done(a);
        });
    }
    public void Read(bool full,Action<Packet> onData,Action<bool> onDone){
        ThreadPool.QueueUserWorkItem(delegate {
            bool ok=false;
            try {
                Ensure();
                if(closed)return;
                var req=NewRequest(full?"/api/panel":"/api/panel/quick",14000);
                req.Method="POST";req.ContentLength=0;
                req.Headers["X-Ledger"]="refresh";
                var json=new JavaScriptSerializer();
                using(var resp=req.GetResponse())
                using(var r=new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
                    string line;
                    int n=0;
                    while(!closed && (line=r.ReadLine())!=null){
                        if(line.Length<2 || line.Length>65536)continue;
                        var p=json.Deserialize<Packet>(line);
                        if(p!=null && (p.name=="agy" || p.name=="codex" || p.name=="worker")){
                            n++;onData(p);
                        }
                    }
                    ok=n==(full?3:2);
                }
            }catch{}
            finally{if(!closed)onDone(ok);}
        });
    }
    public void Dispose(){
        lock(gate){
            closed=true;
            if(service!=null){
                try{if(!service.HasExited)service.StandardInput.Close();}catch{}
                service.Dispose();
            }
        }
    }
}
