#if TEST
using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SkaffaCast {
internal static partial class Taskbar {
    [DllImport("shell32.dll",ExactSpelling=true)]
    static extern int GetCurrentProcessExplicitAppUserModelID(out IntPtr id);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern uint ExtractIconEx(string file,int group,out IntPtr large,out IntPtr small,uint count);
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref Value value);

    static string Read(IPropertyStore store,uint id){
        var key=new PropertyKey{group=ModelKey,property=id};
        Value value;
        store.GetValue(ref key,out value);
        try{return value.type==(ushort)VarEnum.VT_LPWSTR?Marshal.PtrToStringUni(value.text):null;}
        finally{PropVariantClear(ref value);}
    }
    static bool HasLogo(IntPtr handle){
        if(handle==IntPtr.Zero)return false;
        using(var icon=Icon.FromHandle(handle))
        using(var bitmap=icon.ToBitmap()){
            int blue=0,transparent=0;
            for(int y=0;y<bitmap.Height;y++)for(int x=0;x<bitmap.Width;x++){
                var pixel=bitmap.GetPixel(x,y);
                if(pixel.A<64)transparent++;
                if(pixel.A>128&&pixel.B>100&&pixel.B>pixel.R+40)blue++;
            }
            int area=bitmap.Width*bitmap.Height;
            return blue>area*.38&&transparent>area*.24;
        }
    }
    internal static void Test(Window window,Action<bool,string> check){
        IntPtr id;
        Marshal.ThrowExceptionForHR(GetCurrentProcessExplicitAppUserModelID(out id));
        try{check(Marshal.PtrToStringUni(id)==AppId,"process taskbar ID");}
        finally{Marshal.FreeCoTaskMem(id);}
        var hwnd=new WindowInteropHelper(window).EnsureHandle();
        var store=Properties(hwnd);
        try{
            string exe=Assembly.GetExecutingAssembly().Location;
            check(window.ShowInTaskbar&&Read(store,Identity)==AppId,"window taskbar identity");
            check(Read(store,DisplayName)==window.Title&&Read(store,Command)=="\""+exe+"\"","taskbar display name and portable launch path");
            check(Read(store,IconResource)==exe+",-"+IconGroup,"explicit pinned taskbar icon resource");
            IntPtr big,small;
            ExtractIconEx(exe,-IconGroup,out big,out small,1);
            try{check(HasLogo(small)&&HasLogo(big),"embedded icon resource for taskbar group");}
            finally{if(small!=IntPtr.Zero)DestroyIcon(small);if(big!=IntPtr.Zero)DestroyIcon(big);}
            check(HasLogo(SendMessage(hwnd,0x7f,IntPtr.Zero,IntPtr.Zero)),"window small icon");
            check(HasLogo(SendMessage(hwnd,0x7f,new IntPtr(1),IntPtr.Zero)),"window large icon");
            Update(hwnd,null);
            check(Read(store,Identity)==null&&Read(store,IconResource)==null,"release taskbar window properties");
            Update(hwnd,window);
        }finally{Marshal.ReleaseComObject(store);}
    }
}
}
#endif
