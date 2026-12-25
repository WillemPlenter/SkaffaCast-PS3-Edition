using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Input;

namespace SkaffaCast {
internal partial class Interface {
    internal const string DefaultAccent="#61E7FA";
    bool editingSettings,settingColor;
    double hue,saturation,brightness;
    Color draft;
    static BitmapSource wheelBitmap;
    static Color Hsv(double h,double s,double v){
        h=(h%360+360)%360/60;
        int n=(int)h;double f=h-n,p=v*(1-s),q=v*(1-f*s),t=v*(1-(1-f)*s);
        double r,g,b;
        switch(n){
            case 0:r=v;g=t;b=p;break;
            case 1:r=q;g=v;b=p;break;
            case 2:r=p;g=v;b=t;break;
            case 3:r=p;g=q;b=v;break;
            case 4:r=t;g=p;b=v;break;
            default:r=v;g=p;b=q;break;
        }
        return Color.FromRgb((byte)Math.Round(r*255),(byte)Math.Round(g*255),(byte)Math.Round(b*255));
    }
    static string Hex(Color c){return String.Format(CultureInfo.InvariantCulture,"#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
    static bool ParseHex(string raw,out Color color){
        uint value;
        var text=(raw??"").Trim();
        if(text.StartsWith("#"))text=text.Substring(1);
        color=Color.FromRgb(97,231,250);
        if(text.Length!=6||!UInt32.TryParse(text,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out value))return false;
        color=Color.FromRgb((byte)(value>>16),(byte)(value>>8),(byte)value);return true;
    }
    static Color Mix(Color a,Color b,double factor){
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*factor),(byte)(a.G+(b.G-a.G)*factor),(byte)(a.B+(b.B-a.B)*factor));
    }
    static double Light(Color c){return c.ScR*.2126+c.ScG*.7152+c.ScB*.0722;}
    void Brush(string key,Color color){
        var b=new SolidColorBrush(color);b.Freeze();window.Resources[key]=b;
    }
    void Paint(Color c){
        draft=c;
        bool original=Hex(c)==DefaultAccent;
        Color bright=c;
        for(int i=0;i<15&&Light(bright)<.48;i++)bright=Mix(bright,Colors.White,.12);
        var baseColor=Color.FromRgb(16,20,30);
        Brush("accent",c);Brush("mint",bright);
        Brush("ink",Light(c)>.185?Color.FromRgb(5,14,22):Colors.White);
        Brush("page",original?baseColor:Mix(baseColor,c,.045));
        Brush("surface",Mix(Color.FromRgb(22,29,43),c,original?0:.075));
        Brush("modal",Mix(Color.FromRgb(27,35,51),c,original?0:.055));
        Brush("nav",original?Color.FromRgb(21,55,70):Mix(baseColor,bright,.20));
        Brush("selectedRow",original?Color.FromRgb(29,61,81):Mix(baseColor,bright,.23));
        var end=original?Color.FromRgb(196,74,255):Hsv(hue+64,Math.Max(.3,saturation),.97);
        var gradient=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,.3)};
        gradient.GradientStops.Add(new GradientStop(original?Color.FromRgb(25,52,67):Mix(baseColor,c,.17),0));
        gradient.GradientStops.Add(new GradientStop(original?Color.FromRgb(23,43,76):Mix(baseColor,bright,.1),.55));
        gradient.GradientStops.Add(new GradientStop(original?Color.FromRgb(40,38,65):Mix(baseColor,end,.17),1));
        Find<Border>("Hero").Background=gradient;
        var wave=new LinearGradientBrush(Color.FromArgb(0,bright.R,bright.G,bright.B),end,0.0);
        wave.GradientStops.Add(new GradientStop(original?Color.FromRgb(42,220,251):bright,.29));
        wave.GradientStops.Add(new GradientStop(original?Color.FromRgb(74,114,255):Mix(c,end,.42),.58));
        wave.Freeze();
        foreach(var line in Find<Canvas>("Waves").Children.OfType<Polyline>())line.Stroke=wave;
    }
    static BitmapSource Wheel(){
        if(wheelBitmap!=null)return wheelBitmap;
        const int size=328;
        var pixels=new byte[size*size*4];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            double a=(x+.5)/164-1,b=(y+.5)/164-1,d=Math.Sqrt(a*a+b*b);
            if(d>1)continue;
            var color=Hsv(Math.Atan2(b,a)*180/Math.PI,d,1);
            int i=(y*size+x)*4;
            pixels[i]=color.B;pixels[i+1]=color.G;pixels[i+2]=color.R;pixels[i+3]=255;
        }
        wheelBitmap=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);
        wheelBitmap.Freeze();return wheelBitmap;
    }
    void PickHex(string text,bool rewrite){
        Color c;
        ParseHex(text,out c);
        double r=c.R/255d,g=c.G/255d,b=c.B/255d;
        brightness=Math.Max(r,Math.Max(g,b));double delta=brightness-Math.Min(r,Math.Min(g,b));
        hue=delta==0?0:60*(brightness==r?(g-b)/delta:brightness==g?(b-r)/delta+2:(r-g)/delta+4);
        saturation=brightness==0?0:delta/brightness;
        RenderPicker(rewrite);
    }
    void RenderPicker(bool rewrite){
        settingColor=true;
        var marker=Find<Ellipse>("CursorRing");double angle=hue*Math.PI/180;
        Canvas.SetLeft(marker,74.5+82*saturation*Math.Cos(angle));Canvas.SetTop(marker,74.5+82*saturation*Math.Sin(angle));
        Find<Slider>("Brightness").Value=brightness;
        Paint(Hsv(hue,saturation,brightness));
        var input=Find<TextBox>("ColorCode");
        if(rewrite)input.Text=Hex(draft);
        input.ClearValue(Control.BorderBrushProperty);
        settingColor=false;
    }
    void WheelPick(Point point){
        double x=point.X-82,y=point.Y-82;
        hue=Math.Atan2(y,x)*180/Math.PI;
        saturation=Math.Min(1,Math.Sqrt(x*x+y*y)/82);
        if(brightness<.02)brightness=1;
        RenderPicker(true);
    }
    void SetupAppearance(){
        B("GeneralTab").Click+=(s,e)=>PersonalPage(false);
        B("PersonalTab").Click+=(s,e)=>PersonalPage(true);
        var pad=Find<Canvas>("ColorPad");
        pad.MouseLeftButtonDown+=(s,e)=>{pad.CaptureMouse();WheelPick(e.GetPosition(pad));};
        pad.MouseMove+=(s,e)=>{if(pad.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)WheelPick(e.GetPosition(pad));};
        pad.MouseLeftButtonUp+=(s,e)=>pad.ReleaseMouseCapture();
        var bar=Find<Slider>("Brightness");
        bar.ValueChanged+=(s,e)=>{if(!settingColor){brightness=bar.Value;RenderPicker(true);}};
        var code=Find<TextBox>("ColorCode");
        code.TextChanged+=(s,e)=>{
            if(settingColor)return;
            Color value;
            if(ParseHex(code.Text,out value))PickHex(code.Text,false);
            else code.BorderBrush=Brushes.Salmon;
        };
        B("ResetColor").Click+=(s,e)=>PickHex(DefaultAccent,true);
        foreach(var preset in new[]{DefaultAccent,"#6BA1FF","#B28AFF","#FF82BB","#FF916D","#FFD36E","#65E3AF","#F1F4FA"}){
            Color c;ParseHex(preset,out c);
            var b=new Button{Width=25,Height=23,Padding=new Thickness(0),Margin=new Thickness(0,0,9,0),ToolTip=preset,Background=new SolidColorBrush(c)};
            b.Click+=(s,e)=>PickHex(preset,true);
            Find<StackPanel>("Palette").Children.Add(b);
        }
        PickHex(lib.Accent,true);
    }
    void PersonalPage(bool personal){
        Show("Advanced",false);B("AdvancedTab").SetResourceReference(Control.ForegroundProperty,"soft");
        Show("Personal",personal);Show("Extras",personal);Show("AutoPanel",!personal);Show("Prefs",!personal);
        if(personal)Find<Image>("Wheel").Source=Wheel();
        B("GeneralTab").SetResourceReference(Control.ForegroundProperty,personal?"soft":"mint");
        B("PersonalTab").SetResourceReference(Control.ForegroundProperty,personal?"mint":"soft");
        Find<ScrollViewer>("DialogScroll").ScrollToTop();
    }
    void LoadPersonal(bool settings){
        editingSettings=settings;Show("Advanced",false);
        Show("SettingsTabs",settings);Show("Personal",askingEnglish);Show("Extras",false);
        if(!settings)return;
        Find<CheckBox>("AutoServe").IsChecked=lib.AutoServer;
        Find<CheckBox>("TraySwitch").IsChecked=lib.StartInTray;
        Find<CheckBox>("WarnSubs").IsChecked=lib.NotifyMissing;
        PickHex(lib.Accent,true);
        PersonalPage(false);
    }
    void SavePersonal(){
        lib.Accent=Hex(draft);
        lib.AutoServer=Find<CheckBox>("AutoServe").IsChecked==true;
        lib.StartInTray=Find<CheckBox>("TraySwitch").IsChecked==true;
        bool notify=Find<CheckBox>("WarnSubs").IsChecked==true;
        if(!lib.NotifyMissing&&notify)missingPending=true;
        lib.NotifyMissing=notify;
        if(!lib.AutoServer)StopStartupRetry();
    }
}
}
