using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Jarvis.Commands;
using static Jarvis.Desktop.Ui;

namespace Jarvis.Desktop;

public partial class SettingsWindow
{
    void PermissionsPage()
    {
        Header("Permisos","Cada orden se comprueba antes de ejecutarse. Desactiva lo que no necesites.");
        foreach(var a in Enum.GetValues<Permission>())
        {
            Add(Toggle(Commander.PermissionLabel(a),Value.Permissions.Contains(a),v=>
            {
                if(v)Value.Permissions.Add(a);else Value.Permissions.Remove(a);
            }));
        }
        Section("Confirmaciones obligatorias");
        Note("Se pide confirmación en pantalla para cerrar ventanas, renombrar, organizar o enviar archivos a la papelera, bloquear la sesión, apagar o reiniciar. Las rutinas respetan los mismos controles.");
        Note("Los textos leídos y las respuestas del modelo no pueden activar órdenes. La lectura está limitada a las carpetas autorizadas.");
    }
    void FoldersPage()
    {
        Header("Carpetas autorizadas","Solo se buscará en las ubicaciones que elijas. La primera será el destino de carpetas nuevas y notas de texto.");
        Section("Acceso local");
        var locations=new ListBox{MinHeight=132,MaxHeight=239};
        foreach(var f in Value.Roots)
        {
            var entry=new StackPanel();
            entry.Children.Add(Text(f.Alias,14,"#C7EFF6",true));entry.Children.Add(Text(f.Path,12,"#8EADBF"));
            locations.Items.Add(entry);
        }
        if(Value.Roots.Count==0)Note("Todavía no has dado acceso a ninguna carpeta. Puedes empezar con Proyectos o Descargas.");
        else Add(locations);
        int Selected()=>locations.SelectedIndex;
        void UpdateFolder(string directory,int edit=-1)
        {
            string validated=Files.ValidateRoot(directory);
            string? name=Popup.Ask(this,"Nombre de la carpeta","Puedes decir «abre mi carpeta de proyectos» si eliges el alias Proyectos.",edit<0?Path.GetFileName(validated):Value.Roots[edit].Alias);
            if(name==null)return;
            if(Spanish.Key(name).Length==0||name.Length>55)throw new ArgumentException("Usa un alias de 1 a 55 caracteres.");
            if(Value.Roots.Where((_,i)=>i!=edit).Any(r=>Spanish.Key(r.Alias)==Spanish.Key(name)||string.Equals(r.Path,validated,StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("La ruta o el alias ya existen.");
            var item=new Location(name,validated);
            if(edit>=0)Value.Roots[edit]=item;else Value.Roots.Add(item);
            DrawPage();
        }
        Add(Row(Btn("Autorizar carpeta",()=>Change(()=>
        {
            var dlg=new OpenFolderDialog{Title="Autorizar una carpeta local",Multiselect=false};
            if(dlg.ShowDialog(this)==true)UpdateFolder(dlg.FolderName);
        }),true),Btn("Cambiar alias",()=>Change(()=>{if(Selected()>=0)UpdateFolder(Value.Roots[Selected()].Path,Selected());})),
        Btn("Usar primero",()=>{int i=Selected();if(i<1)return;var t=Value.Roots[i];Value.Roots.RemoveAt(i);Value.Roots.Insert(0,t);DrawPage();}),
        Btn("Quitar",()=>{if(Selected()>=0){Value.Roots.RemoveAt(Selected());DrawPage();}})));
        Note("Quitar una ubicación solo retira el permiso. Ningún archivo se borra. Se omiten enlaces, contenido disponible solo en la nube y carpetas privadas.");
        Section("Organización por tipo");
        Note("«Organiza Descargas» propone mover hasta 100 archivos de la carpeta elegida a subcarpetas de documentos, PDF, hojas de cálculo, imágenes, audio y vídeos. Podrás revisar la lista antes de confirmar.");
    }
    void AppPage()
    {
        Header("Aplicaciones","El catálogo se obtiene del menú Inicio, los accesos directos, el Registro y las asociaciones de Windows.");
        Add(Toggle("Permitir solo las aplicaciones seleccionadas",Value.OnlySelectedApps,v=>Value.OnlySelectedApps=v));
        var list=new ListBox{Height=174};
        string filter="";IReadOnlyList<ProgramTarget> available=[];
        var current=new List<ProgramTarget>();
        void Render()
        {
            list.Items.Clear();current=available.Where(x=>Spanish.Key(x.Name).Contains(Spanish.Key(filter))).ToList();
            foreach(var app in current)
            {
                var b=Toggle(app.Name,Value.AllowedApps.Contains(app.Name),enabled=>
                {
                    if(enabled&&!Value.AllowedApps.Contains(app.Name))Value.AllowedApps.Add(app.Name);
                    if(!enabled)Value.AllowedApps.Remove(app.Name);
                });
                b.Margin=new(0,0,0,0);
                b.PreviewMouseDown+=(_,_)=>list.SelectedIndex=current.IndexOf(app);
                list.Items.Add(b);
            }
        }
        async Task Reload(bool refresh=false)
        {
            int page=generation;Message("Leyendo aplicaciones instaladas…");
            available=await assistant.Apps.List(refresh);
            if(page==generation){Render();Message($"{available.Count} programas en el catálogo local.");}
        }
        Section("Buscar una aplicación");
        Add(Input(filter,s=>{filter=s;Render();},"Filtro de aplicaciones"));
        Add(list);
        var selected=new ListBox{MaxHeight=147,MinHeight=48};
        Add(Row(Btn("Añadir alias",()=>Change(()=>
        {
            if(list.SelectedIndex<0)throw new InvalidOperationException("Selecciona una aplicación de la lista.");
            var app=current[list.SelectedIndex];
            var alias=Popup.Ask(this,"Alias para "+app.Name,"Por ejemplo, usa «navegador» para elegir tu navegador preferido.");
            if(string.IsNullOrWhiteSpace(alias))return;
            if(Spanish.Key(alias)==""||alias.Length>55)throw new ArgumentException("Escribe un nombre de hasta 55 caracteres.");
            Value.AppAliases.RemoveAll(a=>Spanish.Key(a.Alias)==Spanish.Key(alias));
            Value.AppAliases.Add(new(alias,app.Name));DrawPage();
        }),true),Btn("Actualizar índice",async()=>await Try(()=>Reload(true)))));
        Section("Alias personalizados");
        foreach(var a in Value.AppAliases)selected.Items.Add(a.Alias+"   →   "+a.Target);
        if(Value.AppAliases.Count==0)Note("Selecciona un programa y pulsa Añadir alias para darle un nombre más fácil de decir.");
        else
        {
            Add(selected);
            Add(Row(Btn("Eliminar alias",()=>{if(selected.SelectedIndex>=0){Value.AppAliases.RemoveAt(selected.SelectedIndex);DrawPage();}})));
        }
        Note("La restricción aplica a órdenes de apertura de aplicaciones. Para limitar páginas, documentos o ventanas, usa los permisos correspondientes.");
        _=Try(()=>Reload());
    }
    void RoutinesPage()
    {
        Header("Rutinas","Elige una frase de activación y escribe una acción por línea. Se ejecutan en orden, hasta doce pasos.");
        var set=new ListBox{MinHeight=78,MaxHeight=140};
        foreach(var r in Value.Routines)set.Items.Add(r.Name+"   ·   "+r.Actions.Length+" pasos");
        if(Value.Routines.Count>0)Add(set);
        Section("Frase de activación");
        var name=Input("",_=>{},"Nombre de rutina");name.MaxLength=55;
        Add(name);
        Section("Acciones");
        var steps=Input("",_=>{},"Acciones de rutina",5);Add(steps);
        void Load(string title,string[] actions){name.Text=title;steps.Text=string.Join(Environment.NewLine,actions);}
        set.SelectionChanged+=(_,_)=>{if(set.SelectedIndex>=0){var r=Value.Routines[set.SelectedIndex];Load(r.Name,r.Actions);}};
        void Example(string title,params string[] commands){set.SelectedIndex=-1;Load(title,commands);}
        Section("Empezar con un ejemplo");
        Add(Row(Btn("Programación",()=>Example("modo programación","abre Visual Studio Code","abre mi carpeta de proyectos","abre el navegador","lee mis notas")),
            Btn("Estudio",()=>Example("modo estudio","pon un temporizador de 25 minutos","ajusta el volumen al 35 por ciento","lee mis notas")),
            Btn("Buenos días",()=>Example("buenos días","salúdame","dime la hora","dime la fecha","lee mis recordatorios"))));
        Add(Row(Btn("Guardar rutina",()=>Change(()=>
        {
            string phrase=name.Text.Trim();
            if(Spanish.Key(phrase)=="" || phrase.Length>55 || Jarvis.Audio.VoiceService.IsStop(phrase))
                throw new ArgumentException("Usa un nombre de rutina que no sea una orden de parada.");
            var lines=steps.Text.Split(['\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            if(lines.Length is 0 or >12||lines.Any(line=>LocalMemory.Sensitive(line)))throw new ArgumentException("Usa de 1 a 12 pasos sin datos sensibles.");
            int edit=set.SelectedIndex;
            var candidate=Value.Copy();
            if(edit>=0)candidate.Routines.RemoveAt(edit);
            if(candidate.Routines.Any(r=>Spanish.Key(r.Name)==Spanish.Key(phrase)))throw new ArgumentException("Esa frase ya está asignada.");
            var newRoutine=new Routine(phrase,lines);
            candidate.Routines.Add(newRoutine);
            var plan=Commander.Expand(phrase,candidate);
            if(plan.Any(a=>a.Tool is Tool.Chat or Tool.Clarify or Tool.Routine or Tool.Stop)||plan.Count>12)throw new ArgumentException("Hay una acción ambigua o recursiva. Revisa las frases y el límite de doce pasos.");
            Value.Routines=candidate.Routines;DrawPage();Message("Rutina preparada. Pulsa Guardar cambios para aplicarla.");
        }),true),Btn("Nueva",()=>Example("")),
        Btn("Eliminar",()=>{if(set.SelectedIndex>=0&&Popup.Confirm(this,"¿Quitar la rutina?",Value.Routines[set.SelectedIndex].Name)){Value.Routines.RemoveAt(set.SelectedIndex);DrawPage();}})));
        Note("Di «activa» seguido del nombre o solamente el nombre de la rutina. Los ejemplos requieren que hayas autorizado las carpetas y aplicaciones indicadas.");
    }
}
