using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace SkaffaCast {
internal static partial class Taskbar {
    const string AppId="SkaffaWilly.SkaffaCast.PS3Edition";
    // The .NET Framework C# compiler stores /win32icon at RT_GROUP_ICON 32512.
    const int IconGroup=32512;
    const uint Command=2,IconResource=3,DisplayName=4,Identity=5;
    static readonly Guid ModelKey=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey {
        public Guid group;
        public uint property;
    }
    // PROPVARIANT for an LPWSTR or VT_EMPTY. SkaffaCast targets Windows x64.
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Value {
        [FieldOffset(0)] public ushort type;
        [FieldOffset(8)] public IntPtr text;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore {
        void GetCount(out uint count);
        void GetAt(uint index,out PropertyKey key);
        void GetValue(ref PropertyKey key,out Value value);
        void SetValue(ref PropertyKey key,ref Value value);
        void Commit();
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
    static extern void SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

    internal static void IdentifyProcess(){
        // Do this before WPF creates its first window.
        int result=SetCurrentProcessExplicitAppUserModelID(AppId);
        if(result<0)Trace.WriteLine("Taskbar ID "+result);
    }

    static IPropertyStore Properties(IntPtr hwnd){
        var iid=typeof(IPropertyStore).GUID;
        IPropertyStore store;
        SHGetPropertyStoreForWindow(hwnd,ref iid,out store);
        return store;
    }
    static void Set(IPropertyStore store,uint id,string text){
        var key=new PropertyKey{group=ModelKey,property=id};
        var value=new Value();
        if(text!=null){value.type=(ushort)VarEnum.VT_LPWSTR;value.text=Marshal.StringToCoTaskMemUni(text);}
        try{store.SetValue(ref key,ref value);}
        finally{if(value.text!=IntPtr.Zero)Marshal.FreeCoTaskMem(value.text);}
    }
    static void Update(IntPtr hwnd,Window window){
        if(hwnd==IntPtr.Zero)return;
        IPropertyStore store=null;
        try{
            store=Properties(hwnd);
            if(window!=null){
                string exe=Assembly.GetExecutingAssembly().Location;
                Set(store,Command,"\""+exe+"\"");
                Set(store,IconResource,exe+",-"+IconGroup);
                Set(store,DisplayName,window.Title);
                // Assign the identity last so Explorer reads all three properties together.
                Set(store,Identity,AppId);
            }else{
                Set(store,Identity,null);
                Set(store,DisplayName,null);
                Set(store,IconResource,null);
                Set(store,Command,null);
            }
        }catch(COMException ex){Trace.WriteLine(ex.Message);}
        catch(UnauthorizedAccessException ex){Trace.WriteLine(ex.Message);}
        finally{if(store!=null)Marshal.ReleaseComObject(store);}
    }
    internal static void Attach(Window window){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("SkaffaCast.ico"))
            window.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        window.ShowInTaskbar=true;
        window.SourceInitialized+=(s,e)=>Update(new WindowInteropHelper(window).Handle,window);
        window.Closing+=(s,e)=>{if(!e.Cancel)Update(new WindowInteropHelper(window).Handle,null);};
    }
}
}
