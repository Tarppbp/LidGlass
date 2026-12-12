using System;
using System.IO;
using System.Threading;
using LidGlass;

class PowerTests
{
    internal class Machine : IPower,IRecovery
    {
        public Guid Id=Guid.NewGuid(), First;
        public uint[] Data={0,1,0,180,2147483467,2147483647};
        public int Fail=-1, Sleeptimes, Calls;
        public bool HoldOn, Saved, PlugOnRestore, Drift, DriftRestore, JournalUnavailable;
        public Action OnBackup;
        public Snapshot Backup;
        public Charge Battery=new Charge(1,98);
        public Machine() { First=Id; }
        public Guid Active() { return Id; }
        public uint Read(Guid plan,int i) { return Data[i]; }
        public void Write(Guid plan,int i,uint v)
        {
            if(Backup==null || plan!=First) throw new Exception("no snapshot or wrong plan");
            if(Fail==i) throw new IOException("test");
            Data[i]=v;
        }
        public void Apply(Guid id)
        {
            if(id!=Id) throw new Exception("unexpected scheme activation");
            if(Drift && Calls==0) Data[3]=45;
            if(DriftRestore && Calls==1) Data[3]=0;
            Calls++;
        }
        public void Hold(bool on) { HoldOn=on; }
        public Charge Status() { return Battery; }
        public bool Hibernate() { Sleeptimes++; return true; }
        public void Save(Snapshot s) { Backup=s;Saved=true; if(OnBackup!=null) OnBackup(); }
        public Snapshot Load() { if(JournalUnavailable) throw new IOException("unreadable"); return Backup; }
        public void Clear() { Backup=null; if(PlugOnRestore) Battery=new Charge(1,12); }
        public bool Restored() { return String.Join(",",Data)=="0,1,0,180,2147483467,2147483647" && !HoldOn && Backup==null; }
    }
    static void Test(bool ok,string name)
    {
        if(!ok) throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void FakeChecks()
    {
        Machine m=new Machine();
        Session s=new Session(m,m);
        s.Start(15);
        Test(s.Enabled && m.HoldOn && String.Join(",",m.Data)=="0,0,0,0,0,0","AC/DC lid and timeouts");
        s.Stop();
        Test(!s.Enabled && m.Restored(),"restore all initial values");
        m.Fail=4;
        try { s.Start(15); } catch(IOException) { }
        Test(!s.Enabled && m.Restored(),"rollback after partial write");
        m.Fail=-1;
        s.Start(15); m.Fail=1;
        try { s.Stop(); } catch(IOException) { }
        Test(s.NeedsRepair && m.Backup!=null && !m.HoldOn && m.Data[3]==180,"keep snapshot if rollback failed");
        m.Fail=-1; s.Stop();
        Test(!s.NeedsRepair && m.Restored(),"retry recovery");
        s.Start(15); m.Data[3]=30;
        Test(!s.Unchanged(),"detect concurrent edit");
        s.Stop();
        Test(m.Data[3]==30 && m.Data[1]==1,"preserve external value");
        m.Data[3]=180; s.Start(15);
        m.Id=Guid.NewGuid();
        Test(!s.Unchanged(),"detect changed active plan");
        s.Stop();
        Test(m.Restored() && m.Id!=m.First,"do not reactivate previous plan");
        m.Id=m.First;
        m.Battery=new Charge(0,15);
        try { s.Start(15); } catch(InvalidOperationException) { }
        Test(!s.Enabled && m.Restored() && m.Sleeptimes==0,"reject low battery startup");
        m.Battery=new Charge(1,13); s.Start(15);
        Test(!s.Protect(15),"never hibernate on AC");
        m.Battery=new Charge(0,-1);
        Test(!s.Protect(15),"ignore unknown battery");
        m.Battery=new Charge(0,12);
        Test(!s.Protect(0) && !s.Protect(10),"configurable cutoff");
        m.PlugOnRestore=true;
        Test(s.Protect(15) && m.Sleeptimes==0 && m.Restored(),"cancel when AC reconnects");
        m.PlugOnRestore=false; s.Start(15); m.Battery=new Charge(0,15);
        Test(s.Protect(15) && m.Sleeptimes==1 && m.Restored() && !s.Protect(15),"restore before low-battery hibernation, once");
        m=new Machine {Drift=true};
        s=new Session(m,m);
        try { s.Start(15); } catch(InvalidOperationException) { }
        Test(!s.Enabled && !m.HoldOn && m.Backup==null && m.Data[3]==45,"reject ignored policy");
        m=new Machine();
        s=new Session(m,m);
        s.Start(15); m.JournalUnavailable=true;
        s.Stop();
        Test(m.Restored(),"live restoration does not depend on reading backup file");
        m=new Machine {DriftRestore=true};
        s=new Session(m,m);
        s.Start(15);
        try { s.Stop(); } catch(IOException) { }
        Test(s.NeedsRepair && m.Backup!=null && !m.HoldOn,"reactivation changed the restored values, keep journal");
        s.Stop();
        Test(m.Restored() && !s.NeedsRepair,"retry rejected restoration");
        m=new Machine();
        m.OnBackup=delegate { m.Data[3]=0; };
        s=new Session(m,m);
        try { s.Start(15); } catch(InvalidOperationException) { }
        Test(!s.Enabled && m.Backup==null && m.Data[1]==1 && m.Data[3]==0,"no overwrite of setting changed before our write");
        m=new Machine();
        m.OnBackup=delegate { m.Battery=new Charge(0,14); };
        s=new Session(m,m);
        try { s.Start(15); } catch(InvalidOperationException) { }
        Test(!s.Enabled && m.Restored() && m.Calls==0 && m.Sleeptimes==0,"battery reaches threshold during guard startup");
        m=new Machine();
        s=new Session(m,m);
        s.Start(15);
        m.HoldOn=false; // Windows releases the original process's thread request on termination.
        new Session(m,m).Stop();
        Test(m.Restored(),"restart recovery uses journal alone");
        m=new Machine();
        m.OnBackup=delegate { throw new IOException("existing journal"); };
        s=new Session(m,m);
        try { s.Start(15); } catch(IOException) { }
        Test(!s.Enabled && s.NeedsRepair && m.Backup!=null && !m.HoldOn && m.Calls==0,"preserve competing journal after setup failure");
    }
    static int Main(string[] args)
    {
        if(args.Length>0 && args[0]=="--guard") return Recovery.Guard(args);
        FakeChecks();
        if(args.Length==0) return 0;
        using(Mutex gate=new Mutex(false,Preferences.Unique))
        {
            if(!Recovery.Lock(gate,0)) throw new Exception("Already running");
            try
            {
                WindowsPower p=new WindowsPower();
                Recovery log=new Recovery();
                Session s=new Session(p,log);
                if(args[0]=="--recover") {s.Stop(); return 0;}
                var original=Snapshot.Take(p);
                Console.WriteLine("BEFORE "+original.Plan+" "+String.Join(",",original.Original));
                if(args[0]!="--live" || p.Status().Source!=1 || log.Load()!=null) return 3;
                try
                {
                    s.Start(15);
                    Console.WriteLine("DURING "+String.Join(",",Snapshot.Take(p).Original));
                    Thread.Sleep(1200);
                    Test(s.Enabled && s.Unchanged(),"live on");
                }
                finally { s.Stop(); }
                var after=Snapshot.Take(p);
                Console.WriteLine("AFTER "+String.Join(",",after.Original));
                Test(after.Plan==original.Plan &&
                    String.Join(",",after.Original)==String.Join(",",original.Original) && log.Load()==null,"live restore");
            }
            finally { gate.ReleaseMutex(); }
        }
        return 0;
    }
}
