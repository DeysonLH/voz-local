using System;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Jarvis.Setup
{
    sealed class SetupWindow:Form
    {
        readonly Installation job;
        readonly bool remove;
        readonly CancellationTokenSource cancel=new CancellationTokenSource();
        readonly Color bg=Color.FromArgb(7,19,31),surface=Color.FromArgb(14,37,53),
            cyan=Color.FromArgb(108,227,234),ink=Color.FromArgb(225,245,249),dim=Color.FromArgb(160,191,206);
        readonly Label heading,detail,status;
        readonly TextBox location;
        readonly CheckBox startup;
        readonly Button browse,ok,back;
        readonly Panel rail,progress;
        bool busy,completed;
        public bool Success=>completed;
        public SetupWindow(Installation install,bool uninstall)
        {
            job=install;remove=uninstall;
            DoubleBuffered=true;
            Text=remove?"Desinstalar Voz Local":"Instalar Voz Local";
            Icon=Icon.ExtractAssociatedIcon(Installation.Self);
            ClientSize=new Size(618,450);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            StartPosition=FormStartPosition.CenterScreen;
            MaximizeBox=false;BackColor=bg;ForeColor=ink;
            Font=new Font("Segoe UI",10);
            LabelAt("Voz Local     /     WINDOWS  x64",124,35,465,23,10,cyan,true);
            heading=LabelAt(remove?"Retirar el asistente":"Tu asistente local",122,58,465,45,20,ink,true);
            string text=remove?"Se eliminarán los componentes instalados y los accesos directos. Se conservarán los archivos modificados, las notas, el historial y tus preferencias.":
                "Incluye conversación, reconocimiento y voz en español sin conexión. La aplicación creará accesos directos en el escritorio y en Inicio.";
            detail=LabelAt(text,35,126,548,65,10.5f,dim);
            LabelAt(remove?"Ubicación instalada":"Carpeta de instalación",35,191,545,28,10,ink,true);
            location=new TextBox{Text=job.Root,ReadOnly=remove,BackColor=surface,ForeColor=ink,
                BorderStyle=BorderStyle.FixedSingle,AutoSize=false,MaxLength=155,AccessibleName="Ruta del programa"};
            Add(location,36,220,remove?546:438,32);
            browse=ActionButton("Elegir…",486,216,97,false);browse.Visible=!remove;browse.Click+=Choose;
            startup=new CheckBox{Text="Iniciar en la bandeja al entrar en Windows",FlatStyle=FlatStyle.Flat,
                Checked=false,ForeColor=ink,Visible=!remove,BackColor=bg};
            Add(startup,36,261,535,31);
            rail=new Panel{BackColor=surface};Add(rail,36,304,546,4);
            progress=new Panel{Dock=DockStyle.Left,Width=0,BackColor=cyan};rail.Controls.Add(progress);
            status=LabelAt(remove?"Si está abierto, selecciona Salir en el menú de la bandeja.":
                string.Format("Se necesitan {0:0.00} GiB de espacio. Se comprobará cada archivo.",Package.Bytes/1073741824d),35,321,549,51,9.5f,dim);
            ok=ActionButton(remove?"Desinstalar":"Instalar",433,382,150,true);
            back=ActionButton("Cancelar",301,382,119,false);
            ok.Click+=Run;
            back.Click+=(_,e)=>Close();
            AcceptButton=ok;CancelButton=back;
            FormClosing+=(_,e)=>
            {
                if(!busy)return;
                e.Cancel=true;
                if(!remove&&!cancel.IsCancellationRequested){cancel.Cancel();status.Text="Revirtiendo los cambios…";}
            };
            Shown+=(_,e)=>Program.Dark(Handle);
        }
        void Add(Control control,int x,int y,int w,int h)
        {
            control.SetBounds(x,y,w,h);Controls.Add(control);
        }
        Label LabelAt(string text,int x,int y,int w,int h,float size,Color color,bool bold=false)
        {
            var v=new Label{Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color,
                UseMnemonic=false,BackColor=bg,AutoEllipsis=true};
            Add(v,x,y,w,h);return v;
        }
        Button ActionButton(string name,int x,int y,int width,bool primary)
        {
            var b=new Button{Text=name,FlatStyle=FlatStyle.Flat,ForeColor=primary?bg:ink,BackColor=primary?cyan:surface,
                Cursor=Cursors.Hand,Font=new Font("Segoe UI",10,primary?FontStyle.Bold:FontStyle.Regular)};
            b.FlatAppearance.BorderSize=0;Add(b,x,y,width,39);return b;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            e.Graphics.ScaleTransform(ClientSize.Width/618f,ClientSize.Height/450f);
            using(var p=new Pen(cyan,2.2f))
            {
                e.Graphics.DrawEllipse(p,52,50,37,37);
                p.Color=Color.FromArgb(52,126,151);p.Width=1.3f;
                e.Graphics.DrawArc(p,44,42,53,53,105,304);
                for(int i=0;i<36;i++)e.Graphics.DrawArc(p,38,36,65,65,i*10,3);
                p.Color=cyan;p.Width=3.4f;
                e.Graphics.DrawArc(p,34,32,73,73,-30,130);
                e.Graphics.DrawArc(p,34,32,73,73,148,60);
            }
        }
        void Choose(object sender,EventArgs args)
        {
            using(var dlg=new FolderBrowserDialog{Description="Elige dónde crear la carpeta JARVIS",ShowNewFolderButton=true})
            {
                if(dlg.ShowDialog(this)==DialogResult.OK)
                    location.Text=Path.GetFileName(dlg.SelectedPath).Equals("JARVIS",StringComparison.OrdinalIgnoreCase)?
                        dlg.SelectedPath:Path.Combine(dlg.SelectedPath,"JARVIS");
            }
        }
        void Report(int percent,string label)
        {
            if(!IsHandleCreated||IsDisposed)return;
            BeginInvoke((Action)(()=>{
                if(!busy||cancel.IsCancellationRequested)return;
                progress.Width=rail.Width*percent/100;status.Text=label+"   ·   "+percent+" %";
            }));
        }
        async void Run(object sender,EventArgs args)
        {
            if(completed)
            {
                try{if(!remove)using(var p=Program.Start(job.App,"",false)){}Close();}
                catch(Exception e){status.Text=e.Message;}
                return;
            }
            if(busy)return;
            busy=true;ok.Enabled=browse.Enabled=location.Enabled=startup.Enabled=false;back.Enabled=!remove;
            status.Text=remove?"Preparando la desinstalación…":"Verificando el paquete…";
            bool auto=startup.Checked;
            string path=location.Text.Trim();
            try
            {
                int preserved=0;
                if(remove)preserved=await Task.Run(()=>job.Uninstall(Report));
                else await Task.Run(()=>job.Install(path,auto,Report,cancel.Token));
                completed=true;busy=false;
                heading.Text=remove?"Aplicación retirada":"Todo preparado";
                status.Text=remove?(preserved>0?"Se conservaron "+preserved+" archivos modificados y tus datos locales.":"Se conservaron tus datos locales."):
                    "Ya puedes configurar la voz y el micrófono.";
                progress.Width=rail.Width;
                ok.Text=remove?"Finalizar":"Abrir Voz Local";ok.Enabled=true;
                back.Text="Cerrar";back.Enabled=true;back.Visible=!remove;ok.Focus();
            }
            catch(OperationCanceledException){busy=false;Close();}
            catch(Exception e)
            {
                busy=false;status.ForeColor=Color.FromArgb(255,184,146);
                status.Text=e.Message;
                if(e.Message.Length>95)MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                ok.Enabled=browse.Enabled=location.Enabled=startup.Enabled=back.Enabled=true;
            }
        }
    }
}
