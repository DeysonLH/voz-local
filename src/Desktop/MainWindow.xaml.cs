using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Jarvis.Audio;
using Jarvis.Commands;

namespace Jarvis.Desktop;

public partial class MainWindow : Window,IInteraction
{
    readonly Assistant assistant;
    readonly bool testing;
    readonly DispatcherTimer reminders=new(){Interval=TimeSpan.FromSeconds(2)};
    Forms.NotifyIcon? tray;
    Forms.ToolStripMenuItem? muteItem;
    HwndSource? source;
    SettingsWindow? settings;
    bool closing,locked,sessionLocked,suspended,registered,canStop;
    readonly SemaphoreSlim sessionChanges=new(1);
    nint previous;
    int ticks;
    const int WakeId=0x4A01,CancelId=0x4A02;
    [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(nint window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(nint window,int id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h,int attribute,ref int value,int size);
    public static Brush Paint(string hex)
    {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));brush.Freeze();return brush;
    }
    internal Assistant Core=>assistant;
    internal Reactor Dial=>Hud;
    public MainWindow(LocalPaths paths,bool test=false)
    {
        testing=test;
        InitializeComponent();
#if QA && !QA_SOAK
        if(test && QaWake.Source is { } replay)assistant=new(paths,this,new Microphone(_=>replay));
        else
#endif
        assistant=new(paths,this);
        if(!test)assistant.Settings.AutoStart=SettingsWindow.StartsWithWindows();
        assistant.Wake+=()=>Dispatch(()=>{if(!locked)Reveal();});
        assistant.Output+=text=>Dispatch(()=>{Response.Text=text;Response.ScrollToEnd();});
        assistant.Heard+=text=>Dispatch(()=>{Request.Text=text;Request.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;});
        assistant.States.Changed+=Display;
        assistant.MicStatus+=_=>Dispatch(UpdatePrivacy);
        Hud.Sample=()=>assistant.Level;
        IsVisibleChanged+=(_,_)=>Hud.SetVisible(IsVisible&&WindowState!=WindowState.Minimized);
        StateChanged+=(_,_)=>Hud.SetVisible(IsVisible&&WindowState!=WindowState.Minimized);
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){assistant.Stop();e.Handled=true;}};
        Closing+=(_,e)=>{if(!closing){e.Cancel=true;Hide();}};
        SourceInitialized+=(_,_)=>SetupWindow();
        if(!testing)
        {
            SystemEvents.SessionSwitch+=SessionChanged;
            SystemEvents.PowerModeChanged+=PowerChanged;
            SystemEvents.SessionEnding+=Ending;
            reminders.Tick+=OnTick;
        }
        ApplyLayout();
    }
    void Dispatch(Action a)
    {
        if(closing)return;
        if(Dispatcher.CheckAccess())a();
        else Dispatcher.BeginInvoke(()=>{if(!closing)a();});
    }
    void SetupWindow()
    {
        var hw=new WindowInteropHelper(this).Handle;
        int dark=1,corners=2;DwmSetWindowAttribute(hw,20,ref dark,sizeof(int));DwmSetWindowAttribute(hw,33,ref corners,sizeof(int));
        source=HwndSource.FromHwnd(hw);
        source?.AddHook(Hook);
        if(!testing)Register();
    }
    public async Task Start(bool trayOnly)
    {
        if(!testing)CreateTray();
        bool first=!assistant.Settings.Configured;
        _=new WindowInteropHelper(this).EnsureHandle();
        if(!trayOnly||first)Show();
        Request.Visibility=Visibility.Collapsed;
        Response.Text=first?"Prepara tu asistente local.":"Todo preparado, "+assistant.Settings.Name+".";
        if(trayOnly&&!first&&Content is FrameworkElement body)
        {
            // Preparar las plantillas antes del primer impulso sin mostrar la ventana ni activar el reloj del HUD.
            var size=new Size(Width,Height);
            body.ApplyTemplate();
            body.Measure(size);
            body.Arrange(new Rect(new Point(0,0),size));
            body.UpdateLayout();
        }
        await assistant.Start();
        UpdatePrivacy();
        if(!testing)reminders.Start();
        if(first&&!testing)await OpenSettings(true);
        if(!trayOnly)Input.Focus();
    }
    void CreateTray()
    {
        var menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
        menu.Items.Add("Mostrar Voz Local",null,(_,_)=>Dispatch(Reveal));
        menu.Items.Add("Activar",null,(_,_)=>Dispatch(WakeNow));
        muteItem=new Forms.ToolStripMenuItem("Activar micrófono",null,(_,_)=>Dispatch(async()=>await ToggleInput()));
        menu.Items.Add(muteItem);
        menu.Items.Add("Detener",null,(_,_)=>Dispatch(()=>assistant.Stop()));
        menu.Items.Add("Ajustes",null,(_,_)=>Dispatch(async()=>await OpenSettings(false)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir",null,(_,_)=>Dispatch(async()=>await Quit()));
        var icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application;
        tray=new Forms.NotifyIcon{Text="Voz Local · Asistente local",Icon=icon,ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatch(WakeNow);};
        tray.BalloonTipClicked+=(_,_)=>Dispatch(Reveal);
    }
    public static bool KeyBinding(string text,out uint mods,out uint key)
    {
        mods=0x4000;key=0;
        foreach(var raw in text.Split('+',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            switch(raw.ToUpperInvariant())
            {
                case "CTRL":case "CONTROL":mods|=2;break;
                case "ALT":mods|=1;break;
                case "SHIFT":case "MAYÚS":mods|=4;break;
                default:
                    if(key!=0 || raw.Length!=1 || !char.IsAsciiLetterOrDigit(raw[0]))return false;
                    key=char.ToUpperInvariant(raw[0]);break;
            }
        }
        return (mods&3)!=0&&key!=0&&!(mods==0x4003&&key=='S');
    }
    void Register()
    {
        if(source==null||testing)return;
        var handle=source.Handle;
        if(registered)UnregisterHotKey(handle,WakeId);
        if(canStop)UnregisterHotKey(handle,CancelId);
        registered=KeyBinding(assistant.Settings.Hotkey,out uint mods,out uint key)&&RegisterHotKey(handle,WakeId,mods,key);
        canStop=RegisterHotKey(handle,CancelId,0x4003,'S');
        UpdatePrivacy();
    }
    nint Hook(nint hwnd,int msg,nint wParam,nint lParam,ref bool handled)
    {
        if(msg==0x0312 && wParam is WakeId or CancelId)
        {
            handled=true;
            if(wParam==WakeId)WakeNow();
            else{assistant.Stop();settings?.CancelAudio();}
        }
        return 0;
    }
    void WakeNow()
    {
        if(locked||closing)return;
        if(settings!=null){settings.Activate();return;}
        var prior=WindowControl.GetForegroundWindow();
        if(prior!=source?.Handle)previous=prior;
        Reveal();
        if(assistant.Busy)assistant.Stop();
        else _=assistant.Activate(previous);
    }
    public void Reveal()
    {
        if(closing)return;
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        if(!testing)Activate();
        if(settings!=null)settings.Activate();
    }
    void ApplyLayout()
    {
        var p=assistant.Settings;bool small=p.Compact;
        var area=SystemParameters.WorkArea;
        Width=Math.Min(area.Width,small?425:820);Height=Math.Min(area.Height,small?508:662);
        Topmost=p.Topmost;
        PinButton.Foreground=Paint(Topmost?"#72EFED":"#A2CBD9");
        CompactButton.Foreground=Paint(small?"#72EFED":"#A2CBD9");
        ReplyArea.Margin=small?new(20,5,20,10):new(34,8,34,14);
        Response.FontSize=small?14:16;Response.MaxHeight=small?72:112;
        Dock.Margin=small?new(10,0,10,13):new(36,0,36,22);
        if(!testing&&!double.IsNaN(Left))Left=Math.Clamp(Left,area.Left,Math.Max(area.Left,area.Right-Width));
        if(!testing&&!double.IsNaN(Top))Top=Math.Clamp(Top,area.Top,Math.Max(area.Top,area.Bottom-Height));
        Hud.Set(assistant.States.State,p.MotionOff,p.Performance==Profile.Lite,IsVisible);
    }
    void UpdatePrivacy()
    {
        bool open=assistant.Mic.Open;
        Privacy.Content=open?"\uE720":"\uEC54";
        Privacy.Foreground=Paint(open?"#79E2E9":"#F3B995");
        Privacy.ToolTip=open?"Cerrar el micrófono y las palmadas":"Activar el micrófono";
        if(muteItem!=null)muteItem.Text=open?"Desactivar micrófono":"Activar micrófono";
        string hint=registered||testing?assistant.Settings.Hotkey.Replace("+"," + ")+"   Activar":"Atajo no disponible · Cambiar en Ajustes";
        Footer.Text=hint+(assistant.Settings.Compact?"":(canStop||testing?"      ·      Ctrl + Alt + S   Detener":"      ·      Esc   Detener"));
        ListenButton.ToolTip=open?"Hablar":"Activar micrófono y hablar";
        if(tray!=null)tray.Text=!open?"Voz Local · Micrófono desactivado":assistant.Settings.Claps?"Voz Local · Palmadas activas":"Voz Local · Sin palmadas";
    }
    public void Display(Phase phase,string caption)=>Dispatch(()=>
    {
        var (label,color)=phase switch
        {
            Phase.SinMicrofono=>("MICRÓFONO DESACTIVADO","#E6B699"),
            Phase.Activando=>("ACTIVANDO","#C2FFFF"),Phase.Escuchando=>("ESCUCHANDO","#62FFF3"),
            Phase.Procesando=>("PROCESANDO","#7ACDF9"),Phase.Ejecutando=>("EJECUTANDO","#76E5CB"),
            Phase.Hablando=>("HABLANDO","#80F4F3"),Phase.Error=>("REVISAR","#FFAA91"),
            Phase.Apagado=>("APAGADO","#A3B6BC"),_=>("EN ESPERA","#82D9E6")
        };
        Lamp.Fill=StateLabel.Foreground=Paint(color);
        StateLabel.Text=label;
        Activity.Text=caption;Activity.Visibility=caption.Length>0?Visibility.Visible:Visibility.Collapsed;
        var p=assistant.Settings;
        Hud.Set(phase,p.MotionOff,p.Performance==Profile.Lite,IsVisible&&WindowState!=WindowState.Minimized);
        StopMark.Fill=phase is Phase.Apagado or Phase.Espera or Phase.SinMicrofono or Phase.Error?Brushes.Transparent:Paint("#95EDF5");
        UpdatePrivacy();
    });
    async Task ToggleInput()
    {
        if(locked||settings!=null)return;
        bool enable=!assistant.Mic.Open;
        if(enable&&assistant.Busy)
        {
            Activity.Text="Detén el turno actual antes de activar el micrófono.";
            Activity.Visibility=Visibility.Visible;
            return;
        }
        await assistant.SetInput(enable,assistant.Settings.Input);
        if(enable==assistant.Mic.Open)Response.Text=enable?"Micrófono activo.":"Captura cerrada. Puedes seguir escribiendo.";
    }
    public void MicrophoneOff()=>Dispatch(UpdatePrivacy);
    public Task<bool> Confirm(string title,string details,CancellationToken ct)=>Dispatcher.InvokeAsync(()=>
    {
        if(ct.IsCancellationRequested||closing||testing)return false;
        Reveal();return Popup.Confirm(this,title,details,ct);
    }).Task;
    public Task<int> Choose(string title,string[] options,CancellationToken ct)=>Dispatcher.InvokeAsync(()=>
    {
        if(ct.IsCancellationRequested||closing||testing)return -1;
        Reveal();return Popup.Choose(this,title,options,ct);
    }).Task;
    void Drag(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton==MouseButton.Left&&e.ButtonState==MouseButtonState.Pressed)
        {
            if(e.ClickCount==2)CompactClick(sender,e);
            else try{DragMove();}catch(InvalidOperationException){}
        }
    }
    void HideClick(object sender,RoutedEventArgs e)=>Hide();
    void MinClick(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    void PinClick(object sender,RoutedEventArgs e)
    {
        var p=assistant.Settings;p.Topmost=!p.Topmost;assistant.Memory.Save(p);
        Topmost=p.Topmost;PinButton.Foreground=Paint(Topmost?"#72EFED":"#A2CBD9");
    }
    void CompactClick(object sender,RoutedEventArgs e)
    {
        var p=assistant.Settings;p.Compact=!p.Compact;assistant.Memory.Save(p);
        if(WindowState==WindowState.Maximized)WindowState=WindowState.Normal;
        double centerX=Left+ActualWidth/2,centerY=Top+ActualHeight/2;
        ApplyLayout();Left=centerX-Width/2;Top=centerY-Height/2;ApplyLayout();
    }
    async void PrivacyClick(object sender,RoutedEventArgs e)=>await ToggleInput();
    async void ListenClick(object sender,RoutedEventArgs e)
    {
        if(locked)return;
        if(assistant.Busy){assistant.Stop();return;}
        if(!assistant.Mic.Open)await ToggleInput();
        if(assistant.Mic.Open)await assistant.Listen(previous);
    }
    void StopClick(object sender,RoutedEventArgs e)=>assistant.Stop();
    void InputChanged(object sender,TextChangedEventArgs e)
    {
        if(Hint!=null)Hint.Visibility=Input.Text.Length==0?Visibility.Visible:Visibility.Hidden;
    }
    void InputKey(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Enter){e.Handled=true;SendClick(sender,e);}
    }
    async void SendClick(object sender,RoutedEventArgs e)
    {
        string msg=Input.Text.Trim();if(msg.Length==0||locked)return;
        if(assistant.Busy && !VoiceService.IsStop(msg)){Activity.Text="Detén el turno actual antes de enviar otro.";Activity.Visibility=Visibility.Visible;return;}
        Input.Clear();Input.Focus();
        await assistant.Submit(msg,previous);
    }
    async void SettingsClick(object sender,RoutedEventArgs e)=>await OpenSettings(false);
    async Task OpenSettings(bool first)
    {
        if(settings!=null){settings.Activate();return;}
        Reveal();
        await assistant.SetPaused(true);
        if(closing)return;
        try
        {
            settings=new SettingsWindow(assistant,first){Owner=this};
            if(settings.ShowDialog()==true)
            {
                await assistant.Apply(settings.Value);
                ApplyLayout();Register();
                if(assistant.States.State!=Phase.Error)Response.Text=first?"Todo preparado, "+assistant.Settings.Name+".":"Ajustes guardados.";
            }
            else if(!locked)await assistant.SetInput(assistant.Settings.Microphone,assistant.Settings.Input,false);
        }
        finally
        {
            settings=null;
            if(!closing)await assistant.SetPaused(locked);
        }
    }
    void OnTick(object? sender,EventArgs e)
    {
        if(locked||closing||settings!=null||assistant.Busy)return;
        var p=assistant.Settings;
        if(++ticks%900==0)assistant.Memory.Retain(p.HistoryDays);
        if(!p.Permissions.Contains(Permission.Memory))return;
        var item=assistant.Memory.Due().FirstOrDefault();if(item==null)return;
        tray?.ShowBalloonTip(6500,"Voz Local  ·  Recordatorio",item.Text[..Math.Min(180,item.Text.Length)],Forms.ToolTipIcon.Info);
        assistant.Memory.Add(RecordType.Note,"Aviso · "+item.Text);
        assistant.Memory.Delete(item.Id);
        _=assistant.Announce(item.Text);
    }
    void SessionChanged(object sender,SessionSwitchEventArgs e)
    {
        if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            Dispatch(async()=>{sessionLocked=e.Reason==SessionSwitchReason.SessionLock;await SessionPause();});
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs e)
    {
        if(e.Mode is PowerModes.Suspend or PowerModes.Resume)
            Dispatch(async()=>{suspended=e.Mode==PowerModes.Suspend;await SessionPause();});
    }
    async Task SessionPause()
    {
        bool value=sessionLocked||suspended;
        if(closing||value==locked)return;
        locked=value;
        await sessionChanges.WaitAsync();
        try
        {
            if(closing)return;
            if(value)
            {
                settings?.CancelAudio();
                await assistant.SetPaused(true);
                await assistant.SetInput(false,"",false);
                assistant.Engines.UnloadIdle();
            }
            else if(!locked&&settings==null)
            {
                await assistant.SetInput(assistant.Settings.Microphone,assistant.Settings.Input,false);
                if(!locked)await assistant.SetPaused(false);
            }
        }
        finally{sessionChanges.Release();}
    }
    void Ending(object sender,SessionEndingEventArgs e)=>Dispatch(async()=>await Quit());
    public void Recover(string message)
    {
        assistant.Stop();Response.Text=message;StateLabel.Text="REVISAR";Reveal();
    }
    internal async Task Quit()
    {
        if(closing)return;closing=true;
        reminders.Stop();Hud.SetVisible(false);settings?.Close();
        if(source!=null)
        {
            if(registered)UnregisterHotKey(source.Handle,WakeId);
            if(canStop)UnregisterHotKey(source.Handle,CancelId);
            source.RemoveHook(Hook);
        }
        if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Icon?.Dispose();tray.Dispose();}
        if(!testing)
        {
            SystemEvents.SessionSwitch-=SessionChanged;SystemEvents.PowerModeChanged-=PowerChanged;SystemEvents.SessionEnding-=Ending;
        }
        await assistant.Shutdown();Close();
        if(!testing)Application.Current.Shutdown();
    }
}
