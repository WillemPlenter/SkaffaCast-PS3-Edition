using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;

namespace SkaffaCast {
internal static class L {
    internal static readonly string[] Codes={"en","nl","de","fr","es","zh","ja"};
    internal static readonly string[] Names={"English","Nederlands","Deutsch","Français","Español","简体中文","日本語"};
    static readonly string[] Cultures={"en-US","nl-NL","de-DE","fr-FR","es-ES","zh-CN","ja-JP"};
    static readonly Dictionary<string,string[]> data=new Dictionary<string,string[]>();
    static volatile int column=1;
    public static string Code {get{return Codes[column-1];}}
    public static CultureInfo Culture {get{return CultureInfo.GetCultureInfo(Cultures[column-1]);}}
    static L(){
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Languages.txt"),Encoding.UTF8)){
            string line;
            while((line=reader.ReadLine())!=null){
                if(String.IsNullOrWhiteSpace(line))continue;
                var cells=line.Replace("\\n","\n").Split('|');
                if(cells.Length!=8||cells.Any(x=>String.IsNullOrWhiteSpace(x)))throw new InvalidDataException(cells[0]);
                data.Add(cells[0],cells);
            }
        }
    }
    public static string Valid(string code){return Codes.Contains(code)?code:"en";}
    public static string For(string code,string key){return data[key][Array.IndexOf(Codes,Valid(code))+1];}
    public static string T(string key){return data[key][column];}
    public static string F(string key,params object[] args){return String.Format(Culture,T(key),args);}
    public static void Set(string code,Window w){
        column=Array.IndexOf(Codes,Valid(code))+1;
        w.Language=XmlLanguage.GetLanguage(Culture.Name);
        foreach(var pair in data)w.Resources[pair.Key]=pair.Value[column];
    }
}
internal sealed class Languages {
    static readonly string[] top={"eng","nld","deu","fra","spa","zho","jpn","ita"};
    static readonly string[] dutch={"Engels","Nederlands","Duits","Frans","Spaans","Chinees","Japans","Italiaans"};
    static readonly Dictionary<string,string> aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string,string> names=new Dictionary<string,string>();
    static Languages(){
        foreach(var culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures)){
            if(culture.Name==""||culture.Name.Contains("-"))continue;
            string code=culture.ThreeLetterISOLanguageName;
            if(code.Length!=3)continue;
            names[code]=culture.NativeName+" ("+code+")";
            foreach(string k in new[]{code,culture.TwoLetterISOLanguageName,culture.EnglishName,culture.NativeName})aliases[k]=code;
        }
        foreach(string code in top){aliases[code]=code;names[code]=code;}
        for(int i=0;i<top.Length;i++)aliases[dutch[i]]=top[i];
        string[] pairs={"en eng","nl nld","de deu","fr fra","es spa","ja jpn","zh zho","it ita","dut nld","fre fra","ger deu","chi zho","cmn zho","Mandarin zho","官话 zho","español spa","cze ces","gre ell","rum ron","slo slk","per fas","baq eus","wel cym","nor nor","nob nor","English eng","Engels eng","Nederlands nld","Deutsch deu","Français fra","Español spa","中文 zho","日本語 jpn"};
        foreach(string p in pairs){var parts=p.Split(' ');aliases[parts[0]]=parts[1];}
    }
    public string Code{get;private set;}
    public string Name{get{return top.Contains(Code)?L.T(Code):names[Code];}}
    public static string Valid(string c){return c!=null&&names.ContainsKey(c)?c:"eng";}
    public static Languages[] Choices(){
        return top.Concat(names.Keys.Except(top).OrderBy(k=>names[k])).Select(k=>new Languages{Code=k}).ToArray();
    }
    public static string Resolve(string tag,string title){
        string code;
        if(!String.IsNullOrEmpty(tag)&&tag!="und"&&tag!="unk"){
            return aliases.TryGetValue(tag,out code)?code:tag;
        }
        string words=title.Trim().Replace('_',' ');
        foreach(string token in Regex.Split(words,@"[^\p{L}]+").Take(4)){
            if(token.Length>=3&&aliases.TryGetValue(token,out code))return code;
        }
        if(aliases.TryGetValue(words,out code))return code;
        if(Regex.IsMatch(words,"英语|英語"))return "eng";
        if(Regex.IsMatch(words,"中文|普通话|国语"))return "zho";
        if(Regex.IsMatch(words,"日本語|日语"))return "jpn";
        return "";
    }
    public static string CanonicalLabel(string code){
        int i=Array.IndexOf(top,code);return i>=0?dutch[i]:code.ToUpperInvariant();
    }
    public static string TranslateLabel(string label){
        var pieces=label.Split(new[]{"  ·  "},StringSplitOptions.None);
        int i=Array.IndexOf(dutch,pieces[0]);
        if(i>=0)pieces[0]=L.T(top[i]);
        else if(pieces[0]=="Taal onbekend")pieces[0]=L.T("unknown");
        for(int p=1;p<pieces.Length;p++)if(pieces[p]=="Alleen vertalingen")pieces[p]=L.T("forced");
        return String.Join("  ·  ",pieces.Distinct(StringComparer.OrdinalIgnoreCase));
    }
    public static IEnumerable<Caption> BestCaptions(IEnumerable<Caption> list,string pref){
        return list.Where(x=>x.Rank>=0&&(x.TrackCode==pref||x.TrackCode=="eng")).OrderBy(x=>x.TrackCode!=pref).ThenBy(x=>x.Rank).ThenBy(x=>!x.Embedded).ThenBy(x=>x.SortOrder).ThenBy(x=>x.Index);
    }
}
internal partial class Interface {
    bool changingLocale;
    string Preferred(string name){return Languages.Valid(Find<ComboBox>(name).SelectedValue as string);}
    void PreferenceLabels(){
        T("DialogTitle").Text=L.T(askingEnglish?"welcome":"settings");
        B("Apply").Content=L.T(askingEnglish?"continue":"save");B("Back").Content=L.T("back");
        T("Lock").Text=server!=null?L.T("lock"):"";
    }
    void SetLanguage(string code,string audio,string subs){
        changingLocale=true;
        L.Set(code,window);
        Find<ComboBox>("UiLang").SelectedIndex=Array.IndexOf(L.Codes,L.Code);
        foreach(string name in new[]{"AudioLang","SubLang"}){
            var box=Find<ComboBox>(name);
            box.ItemsSource=Languages.Choices();
            box.SelectedValue=name=="AudioLang"?audio:subs;
        }
        T("FF").Text=Converter.Available?"✓   "+L.T("ffReady"):L.T("ffMissing");
        changingLocale=false;
    }
    void SetupLanguages(){
        var box=Find<ComboBox>("UiLang");
        box.ItemsSource=L.Names;
        SetLanguage(lib.Locale,lib.PreferredAudio,lib.PreferredSubs);
        box.SelectionChanged+=(s,e)=>{
            if(changingLocale||box.SelectedIndex<0)return;
            SetLanguage(L.Codes[box.SelectedIndex],Preferred("AudioLang"),Preferred("SubLang"));
            PreferenceLabels();Refresh();State();Message(L.T("privacy"));
        };
        foreach(string id in new[]{"AudioLang","SubLang"}){
            var picker=Find<ComboBox>(id);
            picker.SelectionChanged+=(s,e)=>{if(!changingLocale&&picker.SelectedIndex>=0)Find<CheckBox>(id=="AudioLang"?"AutoAudio":"AutoEnglish").IsChecked=true;};
        }
    }
}
}
