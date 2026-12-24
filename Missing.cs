using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SkaffaCast {
internal partial class Interface {
    bool missingOpen,missingPending;
    bool ReportEnabled {get{return lib.NotifyMissing&&lib.AutoEnglish==true;}}
    static bool WithoutSub(Track t){
        return !t.Music&&!t.Missing&&!t.ManualSub&&t.Scanned&&!t.Sub.Enabled;
    }
    void SetupMissing(){
        B("MissingBadge").Click+=(s,e)=>{missingPending=true;PromptMissing();};
        Find<ListBox>("MissingList").MouseDoubleClick+=(s,e)=>{
            var list=Find<ListBox>("MissingList");
            if(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject)!=null)PickMissing();
        };
    }
    void UpdateMissingBadge(){
        if(!ReportEnabled)missingPending=false;
        int n=ReportEnabled?lib.Items.Count(WithoutSub):0;
        Show("MissingBadge",n>0);
        B("MissingBadge").Content="CC  ·  "+n;
    }
    internal void PromptMissing(){
        if(!missingPending||closing||busy||Scanning||inTray||DialogOpen()||!ReportEnabled)return;
        missingPending=false;
        var titles=lib.Items.Where(WithoutSub).OrderBy(t=>t.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
        if(titles.Count==0)return;
        Dialog(false);missingOpen=true;
        Show("Guide",false);Show("Back",true);Show("MissingPanel",true);
        T("DialogTitle").Text=L.T("unmatched")+"  ·  "+titles.Count;
        var list=Find<ListBox>("MissingList");
        list.ItemsSource=titles;list.SelectedIndex=0;
        B("Back").Content=L.T("close");B("Apply").Content=L.T("subs");B("Back").Focus();
    }
    void PickMissing(){
        var track=Find<ListBox>("MissingList").SelectedItem as Track;
        if(!missingOpen||track==null||!lib.Items.Contains(track))return;
        CloseDialog();search.Clear();R("All").IsChecked=true;
        rows.UnselectAll();rows.SelectedItem=track;rows.ScrollIntoView(track);OpenCaptions(null);
    }
}
}
