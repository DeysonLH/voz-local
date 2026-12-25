using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Jarvis.Commands;
using static Jarvis.Desktop.Ui;

namespace Jarvis.Desktop;

public partial class SettingsWindow
{
    void HistoryPage()
    {
        Header("Memoria y actividad","Revisa los datos de esta cuenta de Windows. Los cambios de registros y las exportaciones se aplican al momento.");
        var db=assistant.Memory;
        Add(Range("Conservar conversaciones y actividad",0,365,Value.HistoryDays,1,x=>x==0?"Sin historial":$"{x:0} días",v=>Value.HistoryDays=(int)v));
        Note("Las notas, preferencias y recordatorios se conservan hasta que los quites. No guardamos grabaciones.");
        RecordType?[] kinds=[null,RecordType.Note,RecordType.Reminder,RecordType.Frequent,RecordType.Action,RecordType.Event];
        string[] sections=["Conversaciones","Notas y preferencias","Recordatorios","Aplicaciones frecuentes","Historial de acciones","Eventos de diagnóstico"];
        int index=0;
        var list=new ListBox{Height=159};
        string filter="";
        var detail=Text("Selecciona un registro para verlo.",13,"#9FC5CF");
        var scroll=new ScrollViewer{Content=detail,MinHeight=34,MaxHeight=110,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new(0,6,0,3)};
        List<Entry> items=[];
        void Render()
        {
            list.Items.Clear();detail.Text="Selecciona un registro para verlo.";
            items=db.Read(kinds[index],500,filter);
            foreach(var row in items)
            {
                string prefix=row.Kind==RecordType.User?"Tú · ":row.Kind==RecordType.Assistant?"Voz Local · ":"";
                var item=Text(prefix+row.ToString().ReplaceLineEndings(" "),13);item.TextWrapping=TextWrapping.NoWrap;item.TextTrimming=TextTrimming.CharacterEllipsis;
                list.Items.Add(item);
            }
            list.Visibility=items.Count==0?Visibility.Collapsed:Visibility.Visible;
            if(items.Count==0)detail.Text="No hay registros en esta selección.";
        }
        Entry Selected()=>list.SelectedIndex>=0 ? items[list.SelectedIndex]:throw new InvalidOperationException("Selecciona un registro.");
        list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex>=0)detail.Text=Selected().Text;};
        Add(Ui.Drop("Tipo de registro",sections,0,i=>{index=i;Render();}));
        Section("Buscar en esta sección");
        Add(Input("",s=>{filter=s;Render();},"Buscar en la memoria"));
        Add(list);Add(scroll);Render();
        void Edit(Entry? row,RecordType kind)
        {
            var text=Popup.Ask(this,row==null?"Nuevo registro":"Editar registro","Texto que guardarás en la memoria local.",row?.Text??"",4);
            if(string.IsNullOrWhiteSpace(text))return;
            if(LocalMemory.Sensitive(text))throw new ArgumentException("Evita guardar credenciales o información sensible.");
            long due=0;
            if(kind==RecordType.Reminder)
            {
                var at=row==null?DateTimeOffset.Now.AddMinutes(15):DateTimeOffset.FromUnixTimeSeconds(row.Due).ToLocalTime();
                var date=Popup.Ask(this,"Fecha y hora","Usa día/mes/año y la hora en formato de 24 horas.",at.ToString("dd/MM/yyyy HH:mm"));
                if(date==null)return;
                if(!DateTimeOffset.TryParseExact(date,"dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var parsed)||parsed<=DateTimeOffset.Now)
                    throw new ArgumentException("Indica una fecha futura con el formato dd/MM/aaaa HH:mm.");
                due=parsed.ToUnixTimeSeconds();
            }
            if(row==null)db.Add(kind,text,due);else db.Edit(row with{Text=text,Due=due});
            Render();Message("Registro guardado.");
        }
        Add(Row(Btn("Editar",()=>Change(()=>
        {
            var row=Selected();
            if(row.Kind is RecordType.Action or RecordType.Event or RecordType.Frequent)throw new InvalidOperationException("Este registro de actividad solo se puede consultar o eliminar.");
            Edit(row,row.Kind);
        })),Btn("Quitar",()=>Change(()=>
        {
            var row=Selected();
            if(Popup.Confirm(this,"¿Eliminar este registro?",row.Text)){db.Delete(row.Id);Render();}
        })),Btn("Vaciar sección",()=>
        {
            if(Popup.Confirm(this,"¿Borrar todos los registros de esta sección?",sections[index]+". También se quitarán los que no coinciden con el filtro.")){db.Clear(kinds[index]);Render();}
        })));
        Add(Row(Btn("Nueva nota",()=>Change(()=>Edit(null,RecordType.Note))),Btn("Nuevo recordatorio",()=>Change(()=>Edit(null,RecordType.Reminder)))));
        Section("Tus datos");
        Add(Row(Btn("Exportar todo",()=>Change(()=>
        {
            var save=new SaveFileDialog{Filter="Datos JSON|*.json",FileName="Memoria_Jarvis_"+DateTime.Today.ToString("yyyyMMdd")+".json",OverwritePrompt=true};
            if(save.ShowDialog(this)==true){db.Export(save.FileName);Message("Copia guardada. Contiene información personal en texto legible.");}
        })),
        Btn("Borrar toda la memoria",()=>Change(()=>
        {
            if(!Popup.Confirm(this,"¿Borrar toda la memoria de Voz Local?","Se eliminarán conversaciones, notas, recordatorios, historial y ajustes locales. No se borrarán documentos, archivos exportados ni pesos de IA."))return;
            if(assistant.Settings.AutoStart)Startup(false);
            assistant.Mic.Close();assistant.Voice.Clear();assistant.Engines.UnloadIdle();
            db.Reset();Value=new Preferences{Configured=true,Performance=Hardware.Read().Recommended};DialogResult=true;
        }))));
    }
}
