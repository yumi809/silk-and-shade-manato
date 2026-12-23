using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace SilkWallpaper
{
    internal static class Native
    {
        internal const int GWL_STYLE=-16,GWL_EXSTYLE=-20;
        internal const long WS_CHILD=0x40000000L,WS_POPUP=0x80000000L,WS_VISIBLE=0x10000000L,
            WS_CAPTION=0x00c00000L,WS_THICKFRAME=0x40000L,WS_SYSMENU=0x80000L,WS_MINIMIZEBOX=0x20000L,WS_MAXIMIZEBOX=0x10000L,
            WS_CLIPSIBLINGS=0x04000000L;
        internal const long EX_TOOLWINDOW=0x80,EX_APPWINDOW=0x40000,EX_TRANSPARENT=0x20,EX_LAYERED=0x80000,
            EX_NOACTIVATE=0x08000000,EX_NOREDIRECTIONBITMAP=0x200000;
        internal const uint SWP_NOSIZE=1,SWP_NOMOVE=2,SWP_NOACTIVATE=0x10,SWP_FRAMECHANGED=0x20,SWP_SHOWWINDOW=0x40,SWP_NOOWNERZORDER=0x200;
        internal const uint GW_HWNDPREV=3;
        internal const int SW_HIDE=0,SW_SHOW=5,SW_SHOWNA=8,WM_CLOSE=0x10,WM_HOTKEY=0x312;
        internal delegate bool EnumProc(IntPtr h,IntPtr l);
        [StructLayout(LayoutKind.Sequential)] internal struct RECT {public int Left,Top,Right,Bottom;public Rectangle Rectangle {get{return Rectangle.FromLTRB(Left,Top,Right,Bottom);}}}
        [StructLayout(LayoutKind.Sequential)] internal struct POINT {public int X,Y;public POINT(int x,int y){X=x;Y=y;}}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string name,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int count);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback,IntPtr param);
        [DllImport("user32.dll")] internal static extern bool EnumChildWindows(IntPtr parent,EnumProc callback,IntPtr param);
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr h,uint command);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] internal static extern IntPtr GetLong(IntPtr h,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)] internal static extern IntPtr SetLong(IntPtr h,int index,IntPtr value);
        [DllImport("user32.dll",SetLastError=true)] internal static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h,int mode);
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] internal static extern bool ScreenToClient(IntPtr h,ref POINT point);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h,out RECT rect);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll",SetLastError=true)] internal static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr h,uint flags);
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
        [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr CreateJobObject(IntPtr attrs,string name);
        [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool SetInformationJobObject(IntPtr job,int type,IntPtr info,uint length);
        [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
        [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr h);
        internal static string ClassName(IntPtr h){var b=new StringBuilder(256);GetClassName(h,b,b.Capacity);return b.ToString();}
        internal static long Style(IntPtr h,int kind){return unchecked((uint)GetLong(h,kind).ToInt64());}
        internal static void Style(IntPtr h,int kind,long value){SetLong(h,kind,new IntPtr(unchecked((int)value)));}
        internal static IntPtr PlayerWindow(int pid)
        {
            IntPtr result=IntPtr.Zero;
            EnumProc inspect=(h,l)=>{uint p;GetWindowThreadProcessId(h,out p);if(p==pid && ClassName(h)=="UnityWndClass"){result=h;return false;}return true;};
            EnumWindows(inspect,IntPtr.Zero);
            return result;
        }
        internal static bool IsDesktopWindow(IntPtr h)
        {
            if(h==IntPtr.Zero)return true;
            string c=ClassName(h);
            return c=="Progman"||c=="WorkerW"||c=="SHELLDLL_DefView"||c=="SysListView32"||c=="Shell_TrayWnd"||c=="Shell_SecondaryTrayWnd";
        }
        internal static bool Covers(Rectangle screen,IntPtr foreground)
        {
            if(IsDesktopWindow(foreground)||IsIconic(foreground)||!IsWindowVisible(foreground))return false;
            int cloaked=0;try{DwmGetWindowAttribute(foreground,14,out cloaked,4);}catch{}
            if(cloaked!=0)return false;
            RECT r;if(!GetWindowRect(foreground,out r))return false;
            var inter=Rectangle.Intersect(screen,r.Rectangle);
            return (long)inter.Width*inter.Height >= (long)screen.Width*screen.Height*.92;
        }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
        internal static bool CoversDesktop(Rectangle screen,IntPtr foreground,IntPtr player)
        {
            if(foreground==player||IsDesktopWindow(foreground)||IsDesktopWindow(GetAncestor(foreground,2)))return false;
            if(!Covers(screen,foreground))return false;
            // Verify that the maximized foreground really covers the desktop.
            // Raised Win11 desktops can expose the wallpaper even while the
            // previous foreground window briefly reports full-screen bounds.
            for(int ix=0;ix<3;ix++)
                for(int iy=0;iy<3;iy++)
                {
                    var hit=WindowFromPoint(new POINT(screen.Left+(int)(screen.Width*(.12f+.38f*ix)),screen.Top+(int)(screen.Height*(.15f+.35f*iy))));
                    if(hit==player||IsDesktopWindow(hit)||IsDesktopWindow(GetAncestor(hit,2)))return false;
                }
            return true;
        }
        internal static IntPtr CreateKillJob()
        {
            // JOBOBJECT_EXTENDED_LIMIT_INFORMATION on x64. LimitFlags is the
            // third DWORD in JOBOBJECT_BASIC_LIMIT_INFORMATION after two Int64s.
            IntPtr job=CreateJobObject(IntPtr.Zero,null);
            if(job==IntPtr.Zero)return IntPtr.Zero;
            IntPtr data=Marshal.AllocHGlobal(144);
            try{
                for(int n=0;n<144;n++)Marshal.WriteByte(data,n,0);
                Marshal.WriteInt32(data,16,0x2000); // KILL_ON_JOB_CLOSE
                if(SetInformationJobObject(job,9,data,144))return job;
                CloseHandle(job);return IntPtr.Zero;
            }finally{Marshal.FreeHGlobal(data);}
        }
    }

    internal sealed class DesktopLayer
    {
        internal IntPtr Parent, Icons;
        internal bool Raised;
        internal string Description {get{return Raised?"Win11 Progman (raised desktop)":"WorkerW";}}
        internal static DesktopLayer Find(bool prepare)
        {
            IntPtr prog=Native.FindWindow("Progman",null);
            if(prog==IntPtr.Zero)return null;
            if(prepare)
            {
                IntPtr ignored;
                Native.SendMessageTimeout(prog,0x052c,new IntPtr(0xD),new IntPtr(1),2,700,out ignored);
                Native.SendMessageTimeout(prog,0x052c,IntPtr.Zero,IntPtr.Zero,2,700,out ignored);
            }
            IntPtr icons=Native.FindWindowEx(prog,IntPtr.Zero,"SHELLDLL_DefView",null);
            bool raised=(Native.Style(prog,Native.GWL_EXSTYLE)&Native.EX_NOREDIRECTIONBITMAP)!=0;
            if(raised && icons!=IntPtr.Zero)
                return new DesktopLayer{Parent=prog,Icons=icons,Raised=true};
            DesktopLayer result=null;
            Native.EnumWindows((h,l)=>{
                var view=Native.FindWindowEx(h,IntPtr.Zero,"SHELLDLL_DefView",null);
                if(view==IntPtr.Zero)return true;
                IntPtr worker=Native.FindWindowEx(IntPtr.Zero,h,"WorkerW",null);
                if(worker!=IntPtr.Zero && Native.FindWindowEx(worker,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero)
                {result=new DesktopLayer{Parent=worker,Icons=IntPtr.Zero,Raised=false};return false;}
                return true;
            },IntPtr.Zero);
            // Do not attach in front of icons if the shell's topology is unknown.
            if(result==null && icons!=IntPtr.Zero)
                result=new DesktopLayer{Parent=prog,Icons=icons,Raised=true};
            return result;
        }

        internal void Attach(IntPtr child,Rectangle screen)
        {
            if(!Native.IsWindow(Parent)||!Native.IsWindow(child))throw new InvalidOperationException("The desktop or wallpaper window is gone.");
            Native.ShowWindow(child,Native.SW_HIDE);
            long style=Native.Style(child,Native.GWL_STYLE);
            style &= ~(Native.WS_POPUP|Native.WS_CAPTION|Native.WS_THICKFRAME|Native.WS_SYSMENU|Native.WS_MINIMIZEBOX|Native.WS_MAXIMIZEBOX);
            Native.Style(child,Native.GWL_STYLE,style|Native.WS_CHILD|Native.WS_CLIPSIBLINGS);
            long ex=Native.Style(child,Native.GWL_EXSTYLE);
            ex &= ~(Native.EX_APPWINDOW|Native.EX_LAYERED);
            ex |= Native.EX_TOOLWINDOW|Native.EX_NOACTIVATE|Native.EX_TRANSPARENT;
            if(Raised)ex|=Native.EX_LAYERED;
            Native.Style(child,Native.GWL_EXSTYLE,ex);
            Native.SetParent(child,Parent);
            if(Native.GetParent(child)!=Parent)throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not attach the wallpaper to the desktop");
            if(Raised && !Native.SetLayeredWindowAttributes(child,0,255,2))
                throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not show the wallpaper on the desktop");
            var pt=new Native.POINT(screen.X,screen.Y);
            Native.ScreenToClient(Parent,ref pt);
            IntPtr after=Raised?Icons:IntPtr.Zero;
            if(!Native.SetWindowPos(child,after,pt.X,pt.Y,screen.Width,screen.Height,Native.SWP_NOACTIVATE|Native.SWP_FRAMECHANGED|Native.SWP_SHOWWINDOW|Native.SWP_NOOWNERZORDER))
                throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not resize the wallpaper");
            Native.ShowWindow(child,Native.SW_SHOWNA);
            EnsureIconOrder(child);
        }

        // Win11 puts the wallpaper and the desktop icons under the same parent.
        // Their relative order can change without a resize or a parent change.
        internal bool EnsureIconOrder(IntPtr child)
        {
            if(!Raised)return false;
            for(var above=Native.GetWindow(child,Native.GW_HWNDPREV);above!=IntPtr.Zero;
                above=Native.GetWindow(above,Native.GW_HWNDPREV))
                if(above==Icons)return false;
            if(Native.GetParent(Icons)!=Parent || Native.GetParent(child)!=Parent)
                throw new InvalidOperationException("The desktop icon layer has changed.");
            if(!Native.SetWindowPos(child,Icons,0,0,0,0,Native.SWP_NOACTIVATE|Native.SWP_NOMOVE|Native.SWP_NOSIZE|Native.SWP_NOOWNERZORDER))
                throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not place the wallpaper behind the icons.");
            return true;
        }
        internal static void Interact(IntPtr child,Rectangle area)
        {
            Native.ShowWindow(child,Native.SW_HIDE);
            // With WS_CHILD still set, GetParent can return the desktop HWND
            // after SetParent(NULL). Check top-level ownership after converting
            // the style to a popup, not while it still has child semantics.
            IntPtr oldParent=Native.GetParent(child);
            IntPtr detached=Native.SetParent(child,IntPtr.Zero);
            if(oldParent!=IntPtr.Zero && detached==IntPtr.Zero && Native.GetParent(child)==oldParent)
                throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not leave the desktop layer");
            long style=Native.Style(child,Native.GWL_STYLE);
            style &= ~(Native.WS_CHILD|Native.WS_CAPTION|Native.WS_THICKFRAME|Native.WS_SYSMENU);
            Native.Style(child,Native.GWL_STYLE,style|Native.WS_POPUP);
            // Clear any stale popup owner; desktop parenting is no longer active.
            Native.SetLong(child,-8,IntPtr.Zero);
            if(Native.GetAncestor(child,2)!=child)
                throw new InvalidOperationException("The menu window is still in the desktop layer");
            long ex=Native.Style(child,Native.GWL_EXSTYLE);
            ex &= ~(Native.EX_LAYERED|Native.EX_NOACTIVATE|Native.EX_TRANSPARENT|Native.EX_TOOLWINDOW);
            Native.Style(child,Native.GWL_EXSTYLE,ex|Native.EX_APPWINDOW);
            if(!Native.SetWindowPos(child,IntPtr.Zero,area.X,area.Y,area.Width,area.Height,Native.SWP_FRAMECHANGED|Native.SWP_SHOWWINDOW))
                throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not change the menu window");
            Native.ShowWindow(child,Native.SW_SHOW);
            // An explicit edit-mode request may originate from a background
            // tray process. Raise once, then immediately remove topmost.
            Native.SetWindowPos(child,new IntPtr(-1),area.X,area.Y,area.Width,area.Height,Native.SWP_SHOWWINDOW|Native.SWP_NOOWNERZORDER);
            Native.SetWindowPos(child,new IntPtr(-2),area.X,area.Y,area.Width,area.Height,Native.SWP_SHOWWINDOW|Native.SWP_NOOWNERZORDER);
            Native.SetForegroundWindow(child);
        }
    }
}
