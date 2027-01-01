using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace SilkWallpaper
{
    internal static class Program
    {
        internal const string Prefix=@"Local\SilkAndShadeWallpaper.";
        internal const string RunName="SilkAndShadeWallpaper";
        internal const string Product="Aster Atelier Wallpaper";
        internal static string ConfigRoot {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Silk","SilkAndShadeWallpaper");}}
        internal static string GetArg(string[] args,string name)
        {int i=Array.IndexOf(args,name);return i>=0&&i+1<args.Length?args[i+1]:null;}
        internal static bool Signal(string name)
        {
            try{using(var e=EventWaitHandle.OpenExisting(Prefix+name)){e.Set();return true;}}catch(WaitHandleCannotBeOpenedException){return false;}
        }
        [STAThread] static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            foreach(string cmd in new[]{"stop","toggle","pause","wallpaper","interactive"})
                if(args.Contains("--"+cmd)){Signal(cmd);return;}
            bool fresh;
            using(var mutex=new Mutex(true,Prefix+"host",out fresh))
            {
                if(!fresh){Signal("interactive");return;}
                try
                {
                    string root=GetArg(args,"--test-root")??ConfigRoot;
                    using(var host=new HostContext(root,GetArg(args,"--test-root")!=null,args.Contains("--start-interactive")))
                        Application.Run(host);
                }
                catch(Exception e){MessageBox.Show(e.Message,Product,MessageBoxButtons.OK,MessageBoxIcon.Error);}
                finally{mutex.ReleaseMutex();}
            }
        }
    }

    internal sealed class HotKeyWindow : NativeWindow, IDisposable
    {
        internal event Action Toggle;
        internal bool Registered;
        internal HotKeyWindow()
        {
            CreateHandle(new CreateParams{Caption="SilkWallpaper.HotKey",Parent=new IntPtr(-3)});
            Registered=Native.RegisterHotKey(Handle,1,0x4000|0x0001|0x0002,0x57); // Ctrl+Alt+W, no repeat
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==Native.WM_HOTKEY && m.WParam.ToInt32()==1){if(Toggle!=null)Toggle();}
            else base.WndProc(ref m);
        }
        public void Dispose(){if(Registered)Native.UnregisterHotKey(Handle,1);DestroyHandle();}
    }

    internal sealed class HostContext : ApplicationContext
    {
        readonly string root, runtime, playerPath;
        readonly bool test;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem interactionItem,pauseItem,statusItem,monitorItem,frameRateItem,soundItem,startupItem,directItem;
        readonly DesktopPointerBridge pointer;
        readonly System.Windows.Forms.Timer timer;
        readonly HotKeyWindow hotkey;
        readonly EventWaitHandle[] signals;
        readonly string[] signalNames={"stop","toggle","pause","wallpaper","interactive"};
        Process player;
        IntPtr hwnd,job;
        DesktopLayer desktop;
        bool interactive,manualPause,locked,suspended,closing,attached,displayChanged;
        bool sound,directMouse=true;
        string monitor="primary",lastMode,lastStatus;
        int frameRate=60;
        bool covered,coverCandidate,modeWriteFailed;
        long coverChanged;
        readonly Stopwatch monotonic=Stopwatch.StartNew();
        DateTime launchTime,restartAfter;
        int failures;
        readonly object logLock=new object();

        internal HostContext(string path,bool testing,bool startInteractive)
        {
            root=Path.GetFullPath(path);test=testing;
            Directory.CreateDirectory(root);
            runtime=Path.Combine(root,"runtime-"+Process.GetCurrentProcess().Id);
            Directory.CreateDirectory(runtime);
            playerPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Player","SilkWallpaperPlayer.exe");
            if(!File.Exists(playerPath))throw new FileNotFoundException("The wallpaper file was not found.",playerPath);
            ReadHostSettings();
            pointer=new DesktopPointerBridge(runtime);
            interactive=startInteractive;
            signals=signalNames.Select(n=>new EventWaitHandle(false,EventResetMode.AutoReset,Program.Prefix+n)).ToArray();
            hotkey=new HotKeyWindow();hotkey.Toggle+=Toggle;
            menu=new ContextMenuStrip();
            statusItem=new ToolStripMenuItem("Starting…"){Enabled=false};
            interactionItem=new ToolStripMenuItem("Open menu  Ctrl+Alt+W",null,(s,e)=>Toggle());
            pauseItem=new ToolStripMenuItem("Pause",null,(s,e)=>{manualPause=!manualPause;RefreshMenu();});
            monitorItem=new ToolStripMenuItem("Monitor");
            frameRateItem=new ToolStripMenuItem("Frames per second");
            soundItem=new ToolStripMenuItem("Sound",null,(s,e)=>{sound=!sound;SaveHostSettings();RefreshMenu();});
            directItem=new ToolStripMenuItem("Touch with the mouse on the desktop",null,(s,e)=>{directMouse=!directMouse;SaveHostSettings();WriteMode();RefreshMenu();});
            startupItem=new ToolStripMenuItem("Start with Windows",null,(s,e)=>SetStartup(!IsStartup()));
            startupItem.Enabled=!test;
            menu.Items.AddRange(new ToolStripItem[]{statusItem,interactionItem,directItem,pauseItem,new ToolStripSeparator(),monitorItem,frameRateItem,soundItem,startupItem,new ToolStripSeparator(),
                new ToolStripMenuItem("Open settings folder",null,(s,e)=>Process.Start("explorer.exe",Quote(root))),
                new ToolStripMenuItem("Quit and restore my wallpaper",null,(s,e)=>Shutdown())});
            menu.Opening+=(s,e)=>{BuildMonitors();RefreshMenu();};
            tray=new NotifyIcon{Text=Program.Product,Visible=true,ContextMenuStrip=menu,Icon=LoadIcon()};
            tray.DoubleClick+=(s,e)=>Toggle();
            foreach(int rate in new[]{60,45})
            {
                int selected=rate;
                frameRateItem.DropDownItems.Add(new ToolStripMenuItem(rate+" FPS",null,(s,e)=>{
                    frameRate=selected;SaveHostSettings();RefreshMenu();
                }){Tag=rate});
            }
            BuildMonitors();RefreshMenu();
            SystemEvents.SessionSwitch+=SessionSwitch;
            SystemEvents.PowerModeChanged+=PowerChanged;
            SystemEvents.DisplaySettingsChanged+=DisplayChanged;
            timer=new System.Windows.Forms.Timer{Interval=100};
            timer.Tick+=(s,e)=>Tick();
            timer.Start();
            Log("HOST START hotkey="+hotkey.Registered+" test="+test);
            if(!test)tray.ShowBalloonTip(5000,Program.Product,"Drag the character to turn, scroll to zoom. Double-click the icon next to the clock to open the menu.",ToolTipIcon.Info);
            LaunchPlayer();
        }

        Icon LoadIcon()
        {
            try{return Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;}
            catch{return SystemIcons.Application;}
        }

        static string Quote(string s){return "\""+s.Replace("\"","")+"\"";}
        void Log(string value)
        {
            lock(logLock)
                try{File.AppendAllText(Path.Combine(root,"host.log"),DateTime.Now.ToString("s")+" "+value+Environment.NewLine);}catch{}
        }
        static void Atomic(string file,string text)
        {
            string tmp=file+".tmp";
            File.WriteAllText(tmp,text);
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }
        static bool TryAtomic(string file,string text)
        {
            try{Atomic(file,text);return true;}
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }

        void ReadHostSettings()
        {
            try{
                foreach(string line in File.ReadAllLines(Path.Combine(root,"host.ini")))
                {
                    int i=line.IndexOf('=');if(i<=0)continue;
                    string k=line.Substring(0,i),v=line.Substring(i+1);
                    if(k=="monitor")monitor=v;
                    if(k=="frameRate"&&(v=="45"||v=="60"))frameRate=int.Parse(v);
                    if(k=="quality"&&(v=="economy"||v=="balanced"))frameRate=45;
                    if(k=="sound")sound=v=="1";
                    if(k=="directMouse")directMouse=v!="0";
                }
            }catch(FileNotFoundException){}
            catch(Exception e){Log("Read settings: "+e.Message);}
        }
        void SaveHostSettings()
        {
            try{Atomic(Path.Combine(root,"host.ini"),"monitor="+monitor+"\nframeRate="+frameRate+"\nsound="+(sound?"1":"0")+"\ndirectMouse="+(directMouse?"1":"0")+"\n");}catch(Exception e){Log("settings: "+e.Message);}
        }
        bool IsStartup()
        {
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                return key!=null&&string.Equals(key.GetValue(Program.RunName) as string,Quote(Application.ExecutablePath),StringComparison.OrdinalIgnoreCase);
        }
        void SetStartup(bool value)
        {
            if(test)return;
            using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {if(value)key.SetValue(Program.RunName,Quote(Application.ExecutablePath));else key.DeleteValue(Program.RunName,false);}
            RefreshMenu();
        }

        Screen SelectedScreen()
        {return Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==monitor)??Screen.PrimaryScreen;}
        Rectangle Bounds(bool edit)
        {
            if(monitor=="all"&&!edit)return SystemInformation.VirtualScreen;
            var screen=SelectedScreen();
            return edit?screen.WorkingArea:screen.Bounds;
        }
        void BuildMonitors()
        {
            monitorItem.DropDownItems.Clear();
            AddMonitor("primary","Primary");
            foreach(var screen in Screen.AllScreens)AddMonitor(screen.DeviceName,screen.DeviceName+" · "+screen.Bounds.Width+"×"+screen.Bounds.Height);
            if(Screen.AllScreens.Length>1)AddMonitor("all","All monitors");
        }
        void AddMonitor(string id,string title)
        {
            var item=new ToolStripMenuItem(title,null,(s,e)=>{monitor=id;SaveHostSettings();try{Reposition();}catch(Exception ex){Fail(ex.Message);}BuildMonitors();}){Checked=monitor==id};
            monitorItem.DropDownItems.Add(item);
        }
        void RefreshMenu()
        {
            interactionItem.Text=(interactive?"Back to desktop":"Open menu")+(hotkey.Registered?"  Ctrl+Alt+W":"");
            pauseItem.Checked=manualPause;
            soundItem.Checked=sound;
            directItem.Checked=directMouse;
            startupItem.Checked=IsStartup();
            foreach(ToolStripMenuItem q in frameRateItem.DropDownItems)q.Checked=(int)q.Tag==frameRate;
            statusItem.Text=attached?(interactive?"Menu open":manualPause?"Paused":"Running"):"Loading…";
        }
        void SessionSwitch(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason==SessionSwitchReason.SessionLock||e.Reason==SessionSwitchReason.SessionLogoff)locked=true;
            else if(e.Reason==SessionSwitchReason.SessionUnlock||e.Reason==SessionSwitchReason.SessionLogon)locked=false;
        }
        void PowerChanged(object sender,PowerModeChangedEventArgs e)
        {if(e.Mode==PowerModes.Suspend)suspended=true;else if(e.Mode==PowerModes.Resume){suspended=false;displayChanged=true;}}
        void DisplayChanged(object sender,EventArgs e){displayChanged=true;}

        void LaunchPlayer()
        {
            if(closing)return;
            attached=false;hwnd=IntPtr.Zero;desktop=null;lastMode=null;
            pointer.ResetPlayer();
            covered=coverCandidate=false;coverChanged=monotonic.ElapsedMilliseconds;
            try{File.Delete(Path.Combine(runtime,"ready.txt"));}catch{}
            try
            {
                WriteMode();
                var b=Bounds(interactive);
                var psi=new ProcessStartInfo(playerPath,"-popupwindow -screen-fullscreen 0 -screen-width "+b.Width+" -screen-height "+b.Height+
                    " -force-d3d11 -logFile "+Quote(Path.Combine(root,"player.log"))+" --silk-wallpaper-dir "+Quote(runtime))
                {UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(playerPath)};
                player=Process.Start(psi);
                launchTime=DateTime.UtcNow;
                job=Native.CreateKillJob();
                if(job!=IntPtr.Zero&&!Native.AssignProcessToJobObject(job,player.Handle)){Native.CloseHandle(job);job=IntPtr.Zero;}
                Log("PLAYER START pid="+player.Id);
            }
            catch(Exception e){Fail(e.Message);}
        }

        void Tick()
        {
            if(closing)return;
            try
            {
                for(int i=0;i<signals.Length;i++)
                    if(signals[i].WaitOne(0)){
                        if(i==0){Shutdown();return;}
                        if(i==1)Toggle();
                        if(i==2){manualPause=!manualPause;RefreshMenu();}
                        if(i==3)SetInteraction(false);
                        if(i==4)SetInteraction(true);
                    }
                if(player==null)
                {
                    if(failures<3&&DateTime.UtcNow>=restartAfter)LaunchPlayer();
                    return;
                }
                if(player.HasExited){Fail("The wallpaper closed, code "+player.ExitCode);return;}
                if(!attached)
                {
                    if(hwnd==IntPtr.Zero)hwnd=Native.PlayerWindow(player.Id);
                    if(hwnd!=IntPtr.Zero && File.Exists(Path.Combine(runtime,"ready.txt")))
                    {
                        Reposition(); failures=0;RefreshMenu();
                    }
                    else if(DateTime.UtcNow-launchTime>TimeSpan.FromSeconds(65))
                    {Fail("The wallpaper did not load in time, see player.log");return;}
                }
                else if(!Native.IsWindow(hwnd)){Fail("The wallpaper window is gone");return;}
                else if(displayChanged||(!interactive&&(desktop==null||!Native.IsWindow(desktop.Parent)||Native.GetParent(hwnd)!=desktop.Parent||
                    (desktop.Raised&&Native.GetParent(desktop.Icons)!=desktop.Parent))))
                {displayChanged=false;Reposition();BuildMonitors();}
                else if(!interactive&&desktop.EnsureIconOrder(hwnd))Log("RESTORED desktop icon order");
                WriteMode();WriteStatus();
            }
            catch(Exception e){Fail(e.Message);}
        }

        void SetInteraction(bool next)
        {
            if(interactive==next)return;
            interactive=next;
            covered=coverCandidate=false;coverChanged=monotonic.ElapsedMilliseconds;
            if(next)manualPause=false;
            if(attached)Reposition();
            WriteMode();RefreshMenu();
        }
        void Toggle()
        {
            try{SetInteraction(!interactive);}
            catch(Exception ex){Fail(ex.Message);}
        }
        void Reposition()
        {
            if(hwnd==IntPtr.Zero||!Native.IsWindow(hwnd))return;
            pointer.Disable();
            if(interactive){DesktopLayer.Interact(hwnd,Bounds(true));desktop=null;}
            else{
                desktop=DesktopLayer.Find(true);
                if(desktop==null){Native.ShowWindow(hwnd,Native.SW_HIDE);throw new InvalidOperationException("The desktop layer for the wallpaper was not found.");}
                desktop.Attach(hwnd,Bounds(false));
            }
            attached=true;
            Log("ATTACHED "+(interactive?"interactive":desktop.Description)+" hwnd="+hwnd+" parent="+Native.GetParent(hwnd)+" bounds="+Bounds(interactive));
            WriteMode();WriteStatus();RefreshMenu();
        }
        void WriteMode()
        {
            long now=monotonic.ElapsedMilliseconds;
            bool candidate=!interactive&&attached&&Native.CoversDesktop(Bounds(false),Native.GetForegroundWindow(),hwnd);
            if(candidate!=coverCandidate){coverCandidate=candidate;coverChanged=now;}
            // Resume quickly when the desktop is visible; pause only after a
            // sustained occlusion so taskbar/desktop focus changes do not flap.
            if(covered!=coverCandidate&&now-coverChanged>=(coverCandidate?1200:0))covered=coverCandidate;
            bool paused=manualPause||locked||suspended||covered;
            pointer.UpdateContext(directMouse&&attached&&!interactive&&!paused&&desktop!=null,Bounds(false),desktop==null?IntPtr.Zero:desktop.Parent,hwnd);
            string mode=paused?"paused":interactive?"interactive":"wallpaper";
            string value=mode+"|"+frameRate+"|"+(sound?"1":"0");
            if(value==lastMode)return;
            // Windows readers may briefly hold the old file without
            // FILE_SHARE_DELETE. Retry on the next timer tick instead of
            // treating normal IPC contention as a fatal player failure.
            if(!TryAtomic(Path.Combine(runtime,"mode.txt"),value))
            {
                if(!modeWriteFailed)Log("Cannot write wallpaper mode, retrying.");
                modeWriteFailed=true;
                return;
            }
            modeWriteFailed=false;
            lastMode=value;Log("MODE "+value);
        }
        void WriteStatus()
        {
            string value="attached="+attached+"\ninteractive="+interactive+"\nmode="+lastMode+"\nhwnd="+hwnd+"\nparent="+Native.GetParent(hwnd)+"\n"+
                "directMouse="+directMouse+"\npointerReady="+pointer.Ready+"\niconCount="+pointer.IconCount+"\n"+
                "pid="+(player==null?0:player.Id)+"\nlayer="+(desktop==null?"none":desktop.Description)+"\nbounds="+Bounds(interactive)+"\n";
            if(value==lastStatus)return;
            if(TryAtomic(Path.Combine(root,"status.txt"),value))lastStatus=value;
        }

        void Fail(string reason)
        {
            Log("ERROR "+reason);StopPlayer();failures++;
            restartAfter=DateTime.UtcNow.AddSeconds(4);
            if(failures>=3){statusItem.Text="Could not start, see the log";tray.ShowBalloonTip(5000,Program.Product,reason,ToolTipIcon.Error);}
        }

        void StopPlayer()
        {
            pointer.Disable();
            if(player!=null)
            {
                try{
                    if(!player.HasExited)
                    {
                        if(hwnd!=IntPtr.Zero)Native.PostMessage(hwnd,Native.WM_CLOSE,IntPtr.Zero,IntPtr.Zero);
                        if(!player.WaitForExit(3500)){player.Kill();player.WaitForExit(2000);}
                    }
                }catch{}
                player.Dispose();player=null;
            }
            if(job!=IntPtr.Zero){Native.CloseHandle(job);job=IntPtr.Zero;}
            hwnd=IntPtr.Zero;attached=false;
        }
        void Shutdown()
        {
            if(closing)return;closing=true;
            timer.Stop();StopPlayer();Log("HOST STOP");
            try{File.Delete(Path.Combine(root,"status.txt"));}catch{}
            tray.Visible=false;ExitThread();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                closing=true;timer.Stop();StopPlayer();
                SystemEvents.SessionSwitch-=SessionSwitch;
                SystemEvents.PowerModeChanged-=PowerChanged;
                SystemEvents.DisplaySettingsChanged-=DisplayChanged;
                tray.Visible=false;tray.Dispose();menu.Dispose();timer.Dispose();hotkey.Dispose();pointer.Dispose();
                foreach(var signal in signals)signal.Dispose();
                try{Directory.Delete(runtime,true);}catch{}
            }
            base.Dispose(disposing);
        }
    }
}
