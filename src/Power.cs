using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.IO;

namespace LidGlass
{
    internal struct Charge
    {
        public readonly int Source, Level;
        public Charge(int source, int level) { Source=source; Level=level; }
        public bool Below(int threshold)
        {
            return threshold>0 && Source==0 && Level>=0 && Level<=threshold;
        }
    }

    // [0,1] lid action, [2,3] idle sleep, [4,5] idle hibernation. AC first in each pair.
    internal interface IPower
    {
        Guid Active();
        uint Read(Guid plan,int i);
        void Write(Guid plan,int i,uint value);
        void Apply(Guid plan);
        void Hold(bool on);
        Charge Status();
        bool Hibernate();
    }

    internal sealed class WindowsPower : IPower
    {
        static readonly Guid Buttons=new Guid("4f971e89-eebd-4455-a8de-9e59040e7347");
        static readonly Guid Sleep=new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        static readonly Guid[] Options={
            new Guid("5ca83367-6e45-459f-a27b-476b1d01c936"),
            new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"),
            new Guid("9d7815a6-7ee4-497e-8888-515a05f02364")
        };
        [StructLayout(LayoutKind.Sequential)]
        struct NativeCharge
        {
            public byte AC, Flag, Percent, Saver;
            public uint Seconds,Full;
        }
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr plan);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid plan);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr h,ref Guid plan,ref Guid group,ref Guid option,out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr h,ref Guid plan,ref Guid group,ref Guid option,out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr h,ref Guid plan,ref Guid group,ref Guid option,uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr h,ref Guid plan,ref Guid group,ref Guid option,uint value);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr ptr);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out NativeCharge charge);
        static void Check(uint code,string operation)
        {
            if(code!=0) throw new InvalidOperationException(operation+"失败（"+code+"）"+new Win32Exception((int)code).Message);
        }
        public Guid Active()
        {
            IntPtr ptr;
            Check(PowerGetActiveScheme(IntPtr.Zero,out ptr),"读取电源计划");
            try { return (Guid)Marshal.PtrToStructure(ptr,typeof(Guid)); }
            finally { LocalFree(ptr); }
        }
        public uint Read(Guid plan,int i)
        {
            Guid group=i<2?Buttons:Sleep, option=Options[i/2];
            uint v;
            Check(i%2==0 ? PowerReadACValueIndex(IntPtr.Zero,ref plan,ref group,ref option,out v)
                         : PowerReadDCValueIndex(IntPtr.Zero,ref plan,ref group,ref option,out v),"读取"+Session.Name(i));
            return v;
        }
        public void Write(Guid plan,int i,uint v)
        {
            Guid group=i<2?Buttons:Sleep, option=Options[i/2];
            Check(i%2==0 ? PowerWriteACValueIndex(IntPtr.Zero,ref plan,ref group,ref option,v)
                         : PowerWriteDCValueIndex(IntPtr.Zero,ref plan,ref group,ref option,v),"写入"+Session.Name(i));
        }
        public void Apply(Guid plan)
        {
            if(Active()!=plan) throw new InvalidOperationException("当前电源计划已切换。");
            Check(PowerSetActiveScheme(IntPtr.Zero,ref plan),"应用电源设置");
        }
        public void Hold(bool on)
        {
            // ES_CONTINUOUS with ES_SYSTEM_REQUIRED only. Leave display blanking and explicit sleep alone.
            if(SetThreadExecutionState(on?0x80000001u:0x80000000u)==0)
                throw new InvalidOperationException(on?"无法请求系统保持运行。":"无法释放运行请求。");
        }
        public Charge Status()
        {
            NativeCharge b;
            if(!GetSystemPowerStatus(out b)) return new Charge(-1,-1);
            return new Charge(b.AC<=1 ? (int)b.AC:-1,
                b.Percent<=100 && (b.Flag&128)==0 ? (int)b.Percent:-1);
        }
        public bool Hibernate()
        {
            return System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Hibernate,false,false);
        }
    }

    internal class Snapshot
    {
        public Guid Plan, Token;
        public uint[] Original=new uint[6];
        public static Snapshot Take(IPower power)
        {
            Snapshot s=new Snapshot {Plan=power.Active(),Token=Guid.NewGuid()};
            for(int i=0;i<6;i++) s.Original[i]=power.Read(s.Plan,i);
            return s;
        }
    }

    internal interface IRecovery
    {
        void Save(Snapshot s);
        Snapshot Load();
        void Clear();
    }

    // A transaction runs on the UI thread. A watchdog only takes over after that process exits.
    internal sealed class Session
    {
        public readonly IPower Power;
        readonly IRecovery log;
        // Keep the live snapshot until restoration has been verified. The disk copy is
        // for another process after a crash, not a dependency for a normal shutdown.
        Snapshot session, pending;
        int attempted;
        bool holding;
        public Session(IPower p,IRecovery recovery) { Power=p; log=recovery; }
        public bool Enabled { get { return session!=null; } }
        public bool NeedsRepair { get; private set; }
        public DateTime Since { get; private set; }
        public static string Name(int i)
        {
            return (i%2==0?"插电":"电池")+new[]{"合盖动作","睡眠时间","休眠时间"}[i/2];
        }
        public void Start(int limit)
        {
            if(Enabled) return;
            if(NeedsRepair || log.Load()!=null) throw new InvalidOperationException("请先恢复上次的电源设置。");
            if(Power.Status().Below(limit)) throw new InvalidOperationException("电量已达到保护值，请接通电源再开启。");
            Snapshot s=Snapshot.Take(Power);
            // The journal owns its own setup cleanup. If setup failed, no settings
            // were written and a different backup must not be rolled back here.
            try { log.Save(s); }
            catch
            {
                try { NeedsRepair=log.Load()!=null; }
                catch { NeedsRepair=true; }
                throw;
            }
            pending=s; attempted=0;
            try
            {
                // The guard handshake may have taken several seconds.
                if(Power.Status().Below(limit)) throw new InvalidOperationException("电量已达到保护值，请接通电源再开启。");
                Power.Hold(true); holding=true;
                for(int i=0;i<6;i++)
                {
                    if(s.Original[i]==0) continue;
                    if(Power.Active()!=s.Plan || Power.Read(s.Plan,i)!=s.Original[i])
                        throw new InvalidOperationException("电源设置正在变动，请重试。");
                    attempted|=1<<i;
                    Power.Write(s.Plan,i,0);
                }
                if(attempted!=0) Power.Apply(s.Plan);
                if(!Matches(s)) throw new InvalidOperationException("系统未接受全部电源设置，请检查系统策略。");
                session=s; Since=DateTime.UtcNow;
            }
            catch(Exception e)
            {
                try { Stop(); }
                catch(Exception rollback) { throw new InvalidOperationException(e.Message+"\n恢复未完成。"+rollback.Message); }
                throw;
            }
        }
        bool Matches(Snapshot s)
        {
            if(Power.Active()!=s.Plan) return false;
            for(int i=0;i<6;i++) if(Power.Read(s.Plan,i)!=0) return false;
            return true;
        }
        public bool Unchanged() { return session==null || Matches(session); }

        // Only restore values we overrode and which still equal our target. Keep later user edits.
        public void Stop()
        {
            session=null;
            NeedsRepair=true;
            try
            {
                if(pending==null)
                {
                    pending=log.Load();
                    // A restarted process only has the original values and the
                    // current power plan. Never restore an originally zero field.
                    attempted=0;
                    if(pending!=null) for(int i=0;i<6;i++)
                        if(pending.Original[i]!=0) attempted|=1<<i;
                }
                Snapshot s=pending;
                if(s!=null && attempted!=0)
                {
                    Exception fail=null;
                    for(int i=0;i<6;i++)
                    {
                        if((attempted & (1<<i))==0) continue;
                        try
                        {
                            uint current=Power.Read(s.Plan,i);
                            if(current!=0)
                            {
                                if(current!=s.Original[i]) attempted&=~(1<<i);
                                continue;
                            }
                            Power.Write(s.Plan,i,s.Original[i]);
                        }
                        catch(Exception ex) { if(fail==null) fail=ex; }
                    }
                    if(attempted!=0 && Power.Active()==s.Plan) Power.Apply(s.Plan);
                    if(fail!=null) throw fail;
                    // Read after activation, since the effective plan can be rewritten
                    // when a policy or vendor utility processes the plan change.
                    for(int i=0;i<6;i++)
                        if((attempted & (1<<i))!=0 && Power.Read(s.Plan,i)!=s.Original[i])
                            throw new IOException(Name(i)+"未恢复，请重试。");
                }
                log.Clear();
                pending=null; attempted=0;
            }
            finally
            {
                if(holding) { Power.Hold(false); holding=false; }
            }
            NeedsRepair=false;
        }
        public bool Protect(int limit)
        {
            if(!Enabled || !Power.Status().Below(limit)) return false;
            Stop();
            // A new AC connection during restoration cancels hibernation.
            if(Power.Status().Below(limit) && !Power.Hibernate())
                throw new InvalidOperationException("已恢复电源设置，但系统未能休眠。请及时充电。");
            return true;
        }
    }
}
