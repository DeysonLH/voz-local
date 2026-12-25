using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace Jarvis.Desktop;

internal static class Ui
{
    public static Brush C(string hex)=>MainWindow.Paint(hex);
    public static TextBlock Text(string value,double size=14,string color="#DDEBF2",bool strong=false)
        =>new(){Text=value,FontSize=size,Foreground=C(color),TextWrapping=TextWrapping.Wrap,
            FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
    public static Button Btn(string label,Action click,bool primary=false)
    {
        var b=new Button{Content=label,HorizontalContentAlignment=HorizontalAlignment.Center,Margin=new(0,3,8,3)};
        if(primary)b.SetResourceReference(FrameworkElement.StyleProperty,"Primary");
        b.Click+=(_,_)=>click();return b;
    }
    public static WrapPanel Row(params UIElement[] buttons)
    {
        var row=new WrapPanel{Margin=new(0,5,0,6)};
        foreach(var b in buttons)row.Children.Add(b);return row;
    }
    public static TextBox Input(string value,Action<string> change,string label,int lines=1)
    {
        var t=new TextBox{Text=value,MaxLength=12000,AcceptsReturn=lines>1,TextWrapping=lines>1?TextWrapping.Wrap:TextWrapping.NoWrap,
            VerticalContentAlignment=lines>1?VerticalAlignment.Top:VerticalAlignment.Center,VerticalScrollBarVisibility=lines>1?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,
            MinHeight=lines>1?lines*21+18:36,MaxHeight=lines>1?lines*24+30:45,Margin=new(0,4,0,6)};
        AutomationProperties.SetName(t,label);
        t.TextChanged+=(_,_)=>change(t.Text);return t;
    }
    public static CheckBox Toggle(string title,bool on,Action<bool> change)
    {
        var b=new CheckBox{Content=Text(title,13.5),IsChecked=on};
        AutomationProperties.SetName(b,title);b.Click+=(_,_)=>change(b.IsChecked==true);return b;
    }
    public static ComboBox Drop(string name,IEnumerable<string> items,int selected,Action<int> change)
    {
        var c=new ComboBox{Margin=new(0,5,0,10),ItemsSource=items.ToArray()};
        c.SelectedIndex=c.Items.Count==0?-1:Math.Clamp(selected,0,c.Items.Count-1);
        AutomationProperties.SetName(c,name);
        c.SelectionChanged+=(_,_)=>{if(c.SelectedIndex>=0)change(c.SelectedIndex);};
        return c;
    }
    public static FrameworkElement Range(string name,double min,double max,double value,double step,Func<double,string> show,Action<double> change)
    {
        var panel=new StackPanel{Margin=new(0,9,0,8)};
        var bar=new DockPanel();
        var current=Text(show(value),13,"#82E1EB",true);
        DockPanel.SetDock(current,Dock.Right);
        bar.Children.Add(current);bar.Children.Add(Text(name,13.5));panel.Children.Add(bar);
        var s=new Slider{Minimum=min,Maximum=max,Value=value,SmallChange=step,LargeChange=step*3,TickFrequency=step,IsSnapToTickEnabled=true,
            IsMoveToPointEnabled=true,Margin=new(0,5,0,0),IsSelectionRangeEnabled=true,SelectionStart=min,SelectionEnd=value};
        AutomationProperties.SetName(s,name);
        s.ValueChanged+=(_,_)=>{s.SelectionEnd=s.Value;current.Text=show(s.Value);change(s.Value);};
        panel.Children.Add(s);return panel;
    }
    public static void Dark(Window window)
    {
        window.SourceInitialized+=(_,_)=>{int v=1;DwmSetWindowAttribute(new WindowInteropHelper(window).Handle,20,ref v,4);};
    }
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(nint h,int attribute,ref int value,int size);
}

internal sealed class Popup : Window
{
    readonly StackPanel body=new();
    public Popup(Window owner,string title,string description)
    {
        Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;Width=Math.Min(520,SystemParameters.WorkArea.Width-28);
        SizeToContent=SizeToContent.Height;MaxHeight=Math.Min(600,SystemParameters.WorkArea.Height-24);
        Background=Ui.C("#081825");WindowStyle=WindowStyle.SingleBorderWindow;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;
        Title="Voz Local";Ui.Dark(this);
        body.Margin=new(24,20,24,20);
        body.Children.Add(Ui.Text(title,20,"#CCF7F8",true));
        if(description!="")body.Children.Add(new ScrollViewer{Content=Ui.Text(description,14,"#B6D4DF"),MaxHeight=235,Margin=new(0,12,0,12),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Content=body;
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){DialogResult=false;e.Handled=true;}};
    }
    bool ShowWithToken(CancellationToken ct)
    {
        using var r=ct.Register(()=>Dispatcher.BeginInvoke(()=>{if(IsVisible)DialogResult=false;}));
        return !ct.IsCancellationRequested && ShowDialog()==true && !ct.IsCancellationRequested;
    }
    void Buttons(string accept)
    {
        var cancel=Ui.Btn("Cancelar",()=>DialogResult=false);
        var yes=Ui.Btn(accept,()=>DialogResult=true,true);
        var bar=Ui.Row(cancel,yes);bar.HorizontalAlignment=HorizontalAlignment.Right;
        body.Children.Add(bar);Loaded+=(_,_)=>cancel.Focus();
    }
    public static bool Confirm(Window owner,string title,string description,CancellationToken ct=default)
    {
        var p=new Popup(owner,title,description);p.Buttons("Confirmar");return p.ShowWithToken(ct);
    }
    public static int Choose(Window owner,string title,string[] options,CancellationToken ct=default)
    {
        var p=new Popup(owner,title,"");
        var list=new ListBox{MaxHeight=315,Margin=new(0,15,0,12),SelectedIndex=0};
        foreach(var s in options)list.Items.Add(Ui.Text(s,13));
        list.SelectedIndex=0;
        list.MouseDoubleClick+=(_,_)=>{if(list.SelectedIndex>=0)p.DialogResult=true;};
        p.body.Children.Add(list);p.Buttons("Seleccionar");
        return p.ShowWithToken(ct)?list.SelectedIndex:-1;
    }
    public static string? Ask(Window owner,string title,string description,string initial="",int lines=1)
    {
        var p=new Popup(owner,title,description);
        var t=Ui.Input(initial,_=>{},title,lines);
        p.body.Children.Add(t);p.Buttons("Aceptar");
        p.Loaded+=(_,_)=>{t.Focus();t.SelectAll();};
        return p.ShowDialog()==true?t.Text.Trim():null;
    }
}
