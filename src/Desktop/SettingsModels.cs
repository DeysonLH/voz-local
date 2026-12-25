using System.Diagnostics;
using System.IO;
using System.Runtime.Intrinsics.X86;
using System.Windows;
using System.Windows.Controls;
using Jarvis.Audio;
using Jarvis.Commands;
using static Jarvis.Desktop.Ui;

namespace Jarvis.Desktop;

public partial class SettingsWindow
{
    void ModelPage()
    {
        Header("Modelos locales","Los modelos incluidos se verifican en tu equipo. Las descargas opcionales solo comienzan al pulsar Descargar.");
        var items=new (string File,string Title)[]
        {
            (Models.Qwen,"Qwen 2.5 · 1.5B Instruct · Q4_K_M"),
            (Models.Base,"Whisper Base · multilingüe Q5_1"),
            (Voice.Profesional.Model(),"Kokoro · Alex y Santa"),
            (Voice.Dave.Model(),"Piper · Dave"),
            (Models.SmallQwen,"Qwen 2.5 · 0.5B · Lite"),
            (Models.Tiny,"Whisper Tiny · Lite"),
            (Models.Small,"Whisper Small · Calidad"),
            (Voice.Ald.Model(),"Piper · Ald")
        };
        var bars=new List<(string File,TextBlock Label,Button Action)>();
        int n=0;
        foreach(var item in items)
        {
            if(n==0||n==4)Section(n==0?"Paquete sin conexión":"Opcionales");
            n++;
            var box=new DockPanel{Margin=new(0,5,0,5)};
            var caption=Text("Comprobando…",12,"#85AEBA");
            bool installed=assistant.Models.Available(item.File);
            var action=Btn(installed?"Verificar":"Descargar",async()=>await Try(()=>Download(item.File)));
            action.IsEnabled=!installed;action.Margin=new(8,0,0,0);
            DockPanel.SetDock(action,Dock.Right);box.Children.Add(action);
            var detail=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            detail.Children.Add(Text(item.Title,14));detail.Children.Add(caption);
            box.Children.Add(detail);Add(box);bars.Add((item.File,caption,action));
        }
        Add(Row(Btn("Verificar otra vez",DrawPage)));
        Note("Cada archivo se comprueba mediante SHA-256. Puedes trabajar por texto aunque no haya un dispositivo de audio.");
        _=VerifyList(bars,pageStop.Token);
    }
    async Task VerifyList(List<(string File,TextBlock Label,Button Action)> items,CancellationToken ct)
    {
        int failed=0;
        try
        {
            foreach(var item in items.OrderBy(t=>Models.Set(t.File).Sum(m=>m.Bytes)))
            {
                var parts=Models.Set(item.File).ToArray();bool ok=true;
                foreach(var part in parts)
                    if(!await assistant.Models.CheckAsync(part,ct,true)){ok=false;break;}
                if(ct.IsCancellationRequested||closed)return;
                bool included=parts[0].Bundled;
                if(!ok&&included)failed++;
                item.Label.Text=Hardware.Size(parts.Sum(m=>m.Bytes))+"   ·   "+(ok?"Integridad verificada":included?"Falta o está dañado":"Sin instalar");
                item.Label.Foreground=C(ok?"#80D8CB":included?"#FFB38C":"#8CAEBF");
                item.Action.Content=ok?"Verificado":included?"Reparar":"Descargar";item.Action.IsEnabled=!ok;
            }
            Message(failed==0?"Paquete principal verificado.":$"Revisa {failed} componentes del paquete principal.",failed>0);
        }
        catch(OperationCanceledException){}
        catch(Exception e){if(!ct.IsCancellationRequested)Message(e.Message,true);}
    }
    async Task Download(string name)
    {
        if(downloading)return;
        var list=Models.Set(name).ToArray();
        if(!Popup.Confirm(this,"¿Descargar desde Hugging Face?",list[0].Repo+"\n"+Hardware.Size(list.Sum(x=>x.Bytes))+" · "+list[0].License+"\n\nSe guardará en la carpeta local de datos tras verificar la integridad."))return;
        downloading=true;downloadStop.Dispose();downloadStop=new();
        pageStop.Cancel();CancelAudio();assistant.Engines.UnloadIdle();Navigation.IsEnabled=Page.IsEnabled=SaveButton.IsEnabled=false;
        BackButton.Content="Cancelar descarga";
        string message="";bool failed=false;
        try
        {
            Message("Conectando con el repositorio oficial…");
            await assistant.Models.DownloadAsync(name,new Progress<double>(x=>Message($"Descargando y verificando · {x:P0}")),downloadStop.Token);
            message="Modelo verificado y disponible.";
        }
        catch(OperationCanceledException){message="Descarga cancelada.";}
        catch(Exception ex){message="No se completó la descarga. "+ex.Message;failed=true;}
        finally
        {
            downloading=false;Navigation.IsEnabled=Page.IsEnabled=SaveButton.IsEnabled=true;
            DrawPage();Message(message,failed);
        }
    }
    void DiagnosticsPage()
    {
        Header("Diagnóstico","Revisa el estado de Windows, los modelos y los procesos de inferencia.");
        var meter=Text("",13.5,"#BFE3EF");
        var checks=Text("",13.5);
        void Refresh()
        {
            var p=assistant.Settings;
            var hw=Hardware.Read();
            meter.Text=$"Memoria de Voz Local   ·   {assistant.Engines.MemoryMb} MiB\n"+
                $"RAM disponible   ·   {hw.AvailableMb} MiB de {hw.TotalMb} MiB\n"+
                $"Procesos de inferencia   ·   {assistant.Engines.ProcessIds.Length}\n"+
                $"Hilos de CPU   ·   {hw.Threads}     AVX2   ·   {(Avx2.IsSupported?"Sí":"No")}\n"+
                $"Perfil guardado   ·   {p.Performance}";
            var paths=assistant.Paths;
            string[] files=[paths.Engine,Path.Combine(paths.EngineFolder,"onnxruntime.dll"),Path.Combine(paths.EngineFolder,@"runtimes\win-x64\whisper.dll"),
                Path.Combine(paths.EngineFolder,@"runtimes\win-x64\native\avx2\llama.dll"),Path.Combine(Environment.SystemDirectory,"vcruntime140.dll"),
                Path.Combine(Environment.SystemDirectory,"vcruntime140_1.dll"),Path.Combine(Environment.SystemDirectory,"msvcp140.dll")];
            checks.Text=string.Join("\n",files.Select(file=>(File.Exists(file)?"Disponible   ·   ":"Falta   ·   ")+Path.GetFileName(file)))+
                $"\nMicrófonos detectados   ·   {SoundDevices.All(true).Count-1}\nSalidas de audio   ·   {SoundDevices.All(false).Count-1}";
        }
        Section("Recursos");Add(meter);
        Add(Row(Btn("Actualizar",()=>Change(Refresh)),Btn("Liberar motores",()=>{assistant.Engines.UnloadIdle();assistant.Voice.Clear();Refresh();})));
        Section("Componentes");Add(checks);
        Add(Row(Btn("Comprobar modelos",()=>PageIndex=Array.IndexOf(tabs,"Modelos")),
            Btn("Recuperar ajustes",()=>
            {
                if(!Popup.Confirm(this,"¿Restablecer las preferencias?","Se retirarán alias, permisos y rutinas al guardar. Tus notas y recordatorios se conservarán."))return;
                Value=new Preferences{Performance=Hardware.Read().Recommended,Microphone=false};
                PageIndex=0;Message("Valores restablecidos. Guarda para aplicarlos.");
            })));
        Note("Si falta una biblioteca o no se puede iniciar la inferencia, vuelve a instalar el paquete. Puedes reparar pesos individuales en Modelos.");
        Section("Datos de la aplicación");
        Add(Text(assistant.Paths.Data,12.5,"#AAC9D8"));
        Add(Row(Btn("Abrir ubicación",()=>Change(()=>Process.Start(new ProcessStartInfo(assistant.Paths.Data){UseShellExecute=true}))),
            Btn("Manual del usuario",()=>Change(()=>Process.Start(new ProcessStartInfo(Path.Combine(assistant.Paths.Application,"Manual_Usuario.pdf")){UseShellExecute=true})))));
        Section("Eventos recientes");
        var events=assistant.Memory.Read(RecordType.Event,15);
        Note(events.Count==0?"Sin incidencias registradas.":string.Join("\n",events));
        Change(Refresh);
    }
}
