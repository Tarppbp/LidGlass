using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace LidGlass
{
    internal static class Preferences
    {
        public static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LidGlass");
        public static readonly string Exe=Assembly.GetExecutingAssembly().Location;
        public static readonly string Unique=@"Local\LidGlass.v1."+WindowsIdentity.GetCurrent().User.Value;
        const string Current=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Once=Current+"Once";
        const string RecoveryName="LidGlass.Restore";
        static string Command(string arg) { return "\""+Exe+"\" "+arg; }
        public static bool Startup
        {
            get
            {
                using(RegistryKey key=Registry.CurrentUser.OpenSubKey(Current))
                    return key!=null && (string)key.GetValue("LidGlass")==Command("--tray");
            }
            set
            {
                using(RegistryKey key=Registry.CurrentUser.CreateSubKey(Current))
                {
                    if(value) key.SetValue("LidGlass",Command("--tray"));
                    else if(Startup) key.DeleteValue("LidGlass",false);
                }
            }
        }
        public static void Rescue(bool arm)
        {
            if(!arm)
            {
                // A clean launch should work even when policy denies registry writes.
                using(RegistryKey read=Registry.CurrentUser.OpenSubKey(Once))
                    if(read==null || read.GetValue(RecoveryName) as string!=Command("--recover")) return;
            }
            using(RegistryKey key=arm ? Registry.CurrentUser.CreateSubKey(Once) : Registry.CurrentUser.OpenSubKey(Once,true))
            {
                if(key==null) return;
                if(arm) key.SetValue(RecoveryName,Command("--recover"));
                else if(key.GetValue(RecoveryName) as string==Command("--recover")) key.DeleteValue(RecoveryName,false);
            }
        }
        public static int Threshold
        {
            get
            {
                try
                {
                    int n=Int32.Parse(File.ReadAllText(Path.Combine(Dir,"battery.txt")));
                    if(n==0 || (n>=10 && n<=30 && n%5==0)) return n;
                }
                catch { }
                return 15;
            }
            set
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir,"battery.txt"),value.ToString());
            }
        }
    }

    internal sealed class Recovery : IRecovery
    {
        public static readonly string FileName=Path.Combine(Preferences.Dir,"restore.dat");
        EventWaitHandle stop;
        static string EventName(Guid token) { return Preferences.Unique+".Guard."+token.ToString("N"); }
        public void Save(Snapshot s)
        {
            Directory.CreateDirectory(Preferences.Dir);
            string tmp=FileName+"."+s.Token.ToString("N");
            bool created=false;
            try
            {
                using(MemoryStream payload=new MemoryStream())
                using(BinaryWriter w=new BinaryWriter(payload))
                {
                    w.Write(1); w.Write(s.Token.ToByteArray()); w.Write(s.Plan.ToByteArray());
                    foreach(uint v in s.Original) w.Write(v);
                    using(SHA256 hash=SHA256.Create()) w.Write(hash.ComputeHash(payload.ToArray()));
                    using(FileStream f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        created=true;
                        payload.WriteTo(f); f.Flush(true);
                    }
                }
                // Never replace another transaction's backup, even if it appeared
                // after Start checked the path.
                File.Move(tmp,FileName);
            }
            catch
            {
                if(created) File.Delete(tmp);
                throw;
            }
            try
            {
                Preferences.Rescue(true);
                string name=EventName(s.Token);
                stop=new EventWaitHandle(false,EventResetMode.ManualReset,name);
                using(EventWaitHandle ready=new EventWaitHandle(false,EventResetMode.ManualReset,name+".OK"))
                using(Process parent=Process.GetCurrentProcess())
                using(Process guard=Process.Start(new ProcessStartInfo(Preferences.Exe,
                    "--guard "+parent.Id+" "+s.Token.ToString("N")) {UseShellExecute=false,CreateNoWindow=true}))
                {
                    if(!ready.WaitOne(5000) || guard.HasExited)
                        throw new InvalidOperationException("恢复进程未就绪，已取消开启。");
                }
            }
            catch { Clear(); throw; } // No power setting has been written yet.
        }
        public Snapshot Load()
        {
            byte[] bytes;
            try { bytes=File.ReadAllBytes(FileName); }
            catch(FileNotFoundException) { return null; }
            catch(DirectoryNotFoundException) { return null; }
            if(bytes.Length!=92) throw new IOException("备份长度异常，请检查 "+FileName);
            using(SHA256 hash=SHA256.Create())
            {
                byte[] digest=hash.ComputeHash(bytes,0,60);
                for(int i=0;i<digest.Length;i++)
                    if(digest[i]!=bytes[60+i]) throw new IOException("备份校验失败，请检查 "+FileName);
            }
            using(BinaryReader r=new BinaryReader(new MemoryStream(bytes)))
            {
                if(r.ReadInt32()!=1) throw new IOException("备份版本不匹配。");
                Snapshot s=new Snapshot { Token=new Guid(r.ReadBytes(16)),Plan=new Guid(r.ReadBytes(16)) };
                for(int i=0;i<6;i++) s.Original[i]=r.ReadUInt32();
                return s;
            }
        }
        public void Clear()
        {
            try { File.Delete(FileName); }
            catch(DirectoryNotFoundException) { }
            if(stop!=null) { stop.Set(); stop.Dispose(); stop=null; }
            Preferences.Rescue(false);
        }
        // Process owns the native handle and is disposed after WaitAny. Avoid a
        // late Process.Exited callback touching an already disposed event.
        sealed class ExitHandle : WaitHandle
        {
            public ExitHandle(Process process)
            {
                SafeWaitHandle=new SafeWaitHandle(process.Handle,false);
            }
        }
        public static int Guard(string[] args)
        {
            int pid; Guid token;
            if(args.Length!=3 || !Int32.TryParse(args[1],out pid) || !Guid.TryParseExact(args[2],"N",out token)) return 2;
            string name=EventName(token);
            using(Process owner=Process.GetProcessById(pid))
            using(EventWaitHandle done=EventWaitHandle.OpenExisting(name))
            using(EventWaitHandle ready=EventWaitHandle.OpenExisting(name+".OK"))
            using(ExitHandle died=new ExitHandle(owner))
            {
                ready.Set();
                if(WaitHandle.WaitAny(new WaitHandle[]{done,died})==0) return 0;
            }
            // An abnormal exit releases the same mutex as normal shutdown. A new instance
            // may already have fixed the old settings. Never touch a newer transaction.
            using(Mutex mutex=new Mutex(false,Preferences.Unique))
            {
                if(!Lock(mutex,5000)) return 0;
                try
                {
                    Recovery journal=new Recovery();
                    Snapshot s=journal.Load();
                    if(s!=null && s.Token==token) new Session(new WindowsPower(),journal).Stop();
                }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
        public static bool Lock(Mutex mutex,int ms)
        {
            try { return mutex.WaitOne(ms); } catch(AbandonedMutexException) { return true; }
        }
    }
}
