using System;
using System.Drawing;
using System.Runtime.InteropServices;
using SilkWallpaper;

// Compile alongside NativeDesktop.cs. Exercise real Win32 sibling ordering
// on a private off-screen parent without changing Explorer or user settings.
internal static class DesktopLayerTest
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateWindowEx(int ex, string cls, string name, uint style,
        int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint cmd);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);

    static IntPtr Create(IntPtr parent)
    {
        bool top=parent==IntPtr.Zero;
        IntPtr w=CreateWindowEx(0x08000080,"STATIC",null,top?0x80000000u:0x50000000u,
            top?-16000:0,top?-16000:0,128,128,parent,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(w==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if(top)Native.ShowWindow(w,Native.SW_SHOWNA);
        return w;
    }

    static int Main()
    {
        var parent=Create(IntPtr.Zero);
        var player=Create(IntPtr.Zero);
        try
        {
            var background=Create(parent);
            var icons=Create(parent);
            if(!Native.SetWindowPos(icons,IntPtr.Zero,0,0,128,128,Native.SWP_NOACTIVATE) ||
                GetWindow(parent,5)!=icons || GetWindow(icons,2)!=background)
                throw new InvalidOperationException("Could not establish initial icon order.");
            var layer=new DesktopLayer{Parent=parent,Icons=icons,Raised=true};
            for(int i=0;i<3;i++)
            {
                layer.Attach(player,new Rectangle(-16000,-16000,128,128));
                if(i>0)
                {
                    // Reproduce the observed order after attachment. Parent and
                    // bounds stay valid, so checking only those misses this case.
                    if(!Native.SetWindowPos(player,IntPtr.Zero,0,0,128,128,Native.SWP_NOACTIVATE) ||
                        GetWindow(parent,5)!=player)throw new InvalidOperationException("Failed to raise test player.");
                    if(!layer.EnsureIconOrder(player))return 1;
                }
                if(layer.EnsureIconOrder(player))throw new InvalidOperationException("Unnecessary reorder.");
                bool pass=GetWindow(parent,5)==icons && GetWindow(icons,2)==player &&
                    GetWindow(player,2)==background && Native.IsWindowVisible(player);
                Console.WriteLine("Attach {0}: icons > wallpaper > background = {1}",i+1,pass);
                if(!pass)
                {
                    Console.WriteLine("icons={0} player={1} background={2} visible={3}",icons,player,background,Native.IsWindowVisible(player));
                    for(var w=GetWindow(parent,5);w!=IntPtr.Zero;w=GetWindow(w,2))Console.WriteLine("child "+w);
                    return 1;
                }
            }
            return 0;
        }
        finally{DestroyWindow(player);DestroyWindow(parent);}
    }
}
