using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Shapes;
namespace Ember;
static class UI
{
    public const string White="#EEF2FF",Muted="#A5AFC9",Orange="#FFAC62",Mint="#65E3C3",Red="#FF808A",Base="#1A2030",Dark="#101421",Rule="#2B3448";
    public static Brush ColorOf(string color)
    {
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));b.Freeze();return b;
    }
    public static BitmapImage Art(string path)=>new(new Uri("pack://application:,,,/EmberLens;component/"+path));
    public static TextBlock T(string value,double size=14,string color=White,bool bold=false,bool digits=false)
        =>new(){Text=value,FontSize=size,Foreground=ColorOf(color),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,
            FontFamily=new FontFamily(digits?"Bahnschrift, Microsoft YaHei UI":"Microsoft YaHei UI"),VerticalAlignment=VerticalAlignment.Center};
    public static TextBlock Glyph(string code,double size=16,string color=Muted)=>new(){Text=code,FontSize=size,Foreground=ColorOf(color),FontFamily=new FontFamily("Segoe MDL2 Assets"),VerticalAlignment=VerticalAlignment.Center};
    public static T Gap<T>(this T item,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement
    {item.Margin=new(left,top,right,bottom);return item;}
    public static StackPanel V(params UIElement[] children)
    {
        var panel=new StackPanel();
        foreach(var c in children)panel.Children.Add(c);
        return panel;
    }
    public static StackPanel Row(params UIElement[] children)
    {
        var s=V(children);s.Orientation=Orientation.Horizontal;return s;
    }
    public static Grid Cols(double[] widths,params UIElement[] children)
    {
        var g=new Grid();
        for(int i=0;i<widths.Length;i++)
        {
            double n=widths[i];
            g.ColumnDefinitions.Add(new(){Width=n==0?GridLength.Auto:n>0?new GridLength(n,GridUnitType.Star):new GridLength(-n)});
            if(children.Length>i){Grid.SetColumn(children[i],i);g.Children.Add(children[i]);}
        }
        return g;
    }
    public static Border Panel(UIElement body,int inset=20,string color=Base)=>new(){Background=ColorOf(color),Padding=new(inset),CornerRadius=new(11),Child=body,VerticalAlignment=VerticalAlignment.Top};
    public static Border Divider()=>new(){Background=ColorOf(Rule),Height=1,Margin=new(0,10,0,10)};
    public static Button Btn(string name,Action click,bool primary=false,string icon="",bool clear=false)
    {
        var b=new Button{Content=name,VerticalAlignment=VerticalAlignment.Center};
        if(primary){b.Foreground=ColorOf("#271711");b.Background=ColorOf(Orange);}
        if(clear){b.Background=Brushes.Transparent;b.Foreground=ColorOf(Muted);b.Padding=new(10,6,10,6);b.FontSize=13;}
        if(icon!="")
        {
            b.Content=Row(Glyph(icon,15,primary?Dark:Muted).Gap(right:name.Length>0?7:0),T(name,13,primary?Dark:White,true));
            if(name!="")AutomationProperties.SetName(b,name);
        }
        b.Click+=(_,_)=>click();
        return b;
    }
    public static T Describe<T>(this T element,string name,string hint="",string id="") where T:FrameworkElement
    {
        AutomationProperties.SetName(element,name);
        if(id!="")AutomationProperties.SetAutomationId(element,id);
        if(hint!="")
        {
            element.ToolTip=hint;
            AutomationProperties.SetHelpText(element,hint);
            ToolTipService.SetShowOnDisabled(element,true);
        }
        return element;
    }
    public static Button TabButton(string label,bool selected,Action click)
    {
        var b=Btn(label,click);
        b.Padding=new(12,7,12,7);b.FontSize=14;
        b.Background=ColorOf(selected?"#453229":"#20283B");
        b.Foreground=ColorOf(selected?Orange:"#CAD3EB");
        AutomationProperties.SetItemStatus(b,selected?"当前页":"");
        return b;
    }
    public static Grid PromptBox(TextBox field,string label,string example)
    {
        field.Describe(label,example);
        var prompt=T(example,13,"#929CB4");
        prompt.IsHitTestVisible=false;prompt.Margin=new(13,9,15,0);
        prompt.VerticalAlignment=VerticalAlignment.Top;
        var host=new Grid();host.Put(field,prompt);
        void Refresh()=>prompt.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        field.TextChanged+=(_,_)=>Refresh();Refresh();
        return host;
    }
    public static Grid SearchBox(TextBox field,string label,string example)
    {
        var box=PromptBox(field,label,example);
        var clear=Btn("清除",()=>{field.Clear();field.Focus();},false,"",true)
            .Describe("清除"+label,"清空关键词，恢复完整列表。");
        field.Padding=new(11,8,62,8);
        clear.HorizontalAlignment=HorizontalAlignment.Right;
        clear.Margin=new(0,0,3,0);
        void Refresh()=>clear.Visibility=field.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        field.TextChanged+=(_,_)=>Refresh();Refresh();
        box.Put(clear);return box;
    }
    public static TextBox Input(string text="",double height=40)=>new(){Text=text,Height=height,AcceptsReturn=height>45,VerticalContentAlignment=height>45?VerticalAlignment.Top:VerticalAlignment.Center};
    public static TextBlock Title(string s)=>T(s,17,White,true);
    public static Border Badge(string s,bool info=false)=>new(){Background=ColorOf(info?"#183836":"#3F2D27"),Child=T(s,12,info?Mint:Orange,true),CornerRadius=new(4),Padding=new(9,4,9,4),VerticalAlignment=VerticalAlignment.Center};
    public static Grid Header(string s,UIElement action)=>Cols([1,0],Title(s),action);
    public static TextBlock WrapText(string s,string color=Muted)
    {
        var t=T(s,14,color);
        t.LineHeight=24;return t;
    }
    public static WrapPanel With(this WrapPanel parent,params UIElement[] children){parent.Put(children);return parent;}
    public static void Put(this Panel parent,params UIElement[] children)
    {
        foreach(var c in children)parent.Children.Add(c);
    }
    public static Grid Table(double[] widths,string[] cells,bool header=false,string last="",bool numeric=true)
    {
        var row=Cols(widths);
        for(int i=0;i<cells.Length;i++)
        {
            var item=T(cells[i],header?12:14,i==cells.Length-1&&last!=""?last:header?Muted:White,i==cells.Length-1&&!header,!header&&i>0&&numeric);
            item.TextWrapping=TextWrapping.NoWrap;item.TextTrimming=TextTrimming.CharacterEllipsis;item.ToolTip=cells[i];
            item.TextAlignment=i==0?TextAlignment.Left:TextAlignment.Right;Grid.SetColumn(item,i);row.Children.Add(item);
        }
        return row.Gap(top:6,bottom:6);
    }
}
