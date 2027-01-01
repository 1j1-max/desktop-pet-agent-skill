using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;
using FilePath=System.IO.Path;
using System.Threading.Tasks;

internal sealed class Preferences {
    public int Size=248;
    public bool Quiet=false;
    public bool OnTop=true;
    public bool Positioned=false;
    public double X, Y;
    public int Rotation;
    public string Model="";
    internal static string Location(){
        string file=FilePath.GetFileNameWithoutExtension(System.Reflection.Assembly.GetExecutingAssembly().Location);
        return FilePath.Combine(AppDomain.CurrentDomain.BaseDirectory,file+".local.json");
    }
    internal static Preferences Read(){
        try{
            string f=Location();
            var inf=new FileInfo(f);
            if(!inf.Exists||inf.Length>8192||(inf.Attributes&FileAttributes.ReparsePoint)!=0)return new Preferences();
            var p=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(f,Encoding.UTF8));
            p.Size=Math.Max(135,Math.Min(525,p.Size));
            if(!LocalModel.Valid(p.Model))p.Model="";
            if(Double.IsNaN(p.X)||Double.IsInfinity(p.X)||Double.IsNaN(p.Y)||Double.IsInfinity(p.Y))p.Positioned=false;
            p.Rotation%=360;return p;
        }catch(Exception){return new Preferences();}
    }
    internal bool Save(){
        try{
            string f=Location();
            if(File.Exists(f)&&(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)return false;
            string tmp=f+Guid.NewGuid().ToString("N")+".tmp";
            using(var w=new StreamWriter(new FileStream(tmp,FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false)))
                w.Write(new JavaScriptSerializer().Serialize(this));
            if(File.Exists(f))File.Replace(tmp,f,null);else File.Move(tmp,f);
            return true;
        }catch(Exception){return false;}
    }
}

internal sealed class Desktop : Window {
    internal readonly Body body;
    internal readonly Agent agent;
    readonly Preferences pref;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
    readonly Grid surface=new Grid();
    readonly Border bubble;
    readonly TextBlock sentence;
    readonly Ellipse shadow;
    readonly ContextMenu menu;
    readonly bool test;
    bool pressed,dragging,shutdown,editing,inflight;
    double previous, gaze, gazeY, wantX, wantY, downX, downY, pickX, pickY, prevX, prevY;
    double Now{get{return clock.Elapsed.TotalSeconds;}}
    static SolidColorBrush Paint(string hex){
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;
    }
    static readonly FontFamily UI=new FontFamily("Microsoft YaHei UI, Segoe UI");
    internal Desktop(Body model,bool testing) {
        test=testing;pref=test?new Preferences():Preferences.Read();body=model;
        Title="桌宠  ·  Desktop Pet Agent";
        agent=new Agent(body.CanLook,body.Duration,Environment.TickCount);
        agent.Quiet=pref.Quiet;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;
        Background=Brushes.Transparent;ShowInTaskbar=true;ShowActivated=false;
        WindowStartupLocation=WindowStartupLocation.Manual;
        Topmost=!test&&pref.OnTop;
        FontFamily=UI;UseLayoutRounding=true;
        var page=new Grid();Content=page;
        page.RowDefinitions.Add(new RowDefinition{Height=new GridLength(96)});
        page.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        sentence=new TextBlock{MaxWidth=225,FontSize=14,Foreground=Paint("#163C36"),
            TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,LineHeight=21};
        bubble=new Border{Background=Paint("#FDFBFFF7"),CornerRadius=new CornerRadius(17),
            BorderThickness=new Thickness(1),BorderBrush=Paint("#C8DDD3"),Padding=new Thickness(13,8,13,8),
            Child=sentence,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,
            Margin=new Thickness(6,0,6,-10),IsHitTestVisible=false};
        page.Children.Add(bubble);Grid.SetRow(surface,1);page.Children.Add(surface);
        Grid.SetZIndex(bubble,3);
        var fade=new RadialGradientBrush(Color.FromArgb(65,29,59,56),Color.FromArgb(0,29,59,56));
        shadow=new Ellipse{Fill=fade,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center};
        surface.Children.Add(shadow);surface.Children.Add(body.View);
        menu=new ContextMenu{FontFamily=UI,FontSize=14,MinWidth=202,Padding=new Thickness(4,6,4,6),
            Background=Paint("#FDFFFB"),Foreground=Paint("#183E35"),BorderBrush=Paint("#C9DCD1")};
        ResizePet(pref.Size,false);
        Rect area=SystemParameters.WorkArea;
        if(pref.Positioned){Left=pref.X;Top=pref.Y;}else{Left=area.Right-Width-37;Top=area.Bottom-Height+7;}
        Fit();
        if(!test)Loaded+=delegate{Fit();};
        surface.MouseLeftButtonDown+=Press;
        surface.MouseLeftButtonUp+=Release;
        surface.MouseMove+=Follow;
        surface.MouseLeave+=delegate{wantX=0;wantY=0;};
        surface.LostMouseCapture+=delegate{if(pressed)Finish(false);};
        surface.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){
            if(pressed)Finish(false);
            PopulateMenu();menu.PlacementTarget=surface;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen=true;e.Handled=true;
        };
        surface.MouseWheel+=delegate(object sender,MouseWheelEventArgs e){
            if(!pressed){ResizePet(pref.Size+(e.Delta>0?18:-18),true);e.Handled=true;}
        };
        KeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape&&pressed){Finish(false);return;}
            if(e.Key==Key.Space&&!editing&&!pressed)agent.Pet(Now);
        };
        Closed+=delegate{shutdown=true;timer.Stop();menu.IsOpen=false;Save();};
        agent.Appear(0);
        timer.Tick+=delegate{Draw(Now);};
        Draw(0);
        if(!test)timer.Start();
    }
    internal void ResizePet(int proposed,bool move){
        double oldWidth=Width,oldHeight=Height;
        pref.Size=Math.Max(135,Math.Min(525,proposed));
        Width=Math.Max(260,pref.Size);Height=pref.Size+96;
        body.View.Height=body.View.Width=pref.Size;
        shadow.Width=pref.Size*.57;shadow.Height=pref.Size*.084;
        shadow.Margin=new Thickness(0,pref.Size*(.5+body.ModelHeight/2/1.39-.041),0,0);
        if(move){Left+=(oldWidth-Width)/2;Top+=oldHeight-Height;Fit();Save();}
    }
    void Fit(){
        var total=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
        Left=Agent.Clamp(Left,total.Left-Width*.24,total.Right-Width*.76);
        Top=Agent.Clamp(Top,total.Top-65,total.Bottom-Height+pref.Size*.11);
        if(IsLoaded){
            bool visible=false;
            Point q=PointToScreen(new Point(Width*.5,96+pref.Size/2.0));
            foreach(var s in Forms.Screen.AllScreens)if(s.WorkingArea.Contains((int)q.X,(int)q.Y)){visible=true;break;}
            if(!visible)ResetPosition();
        }
    }
    void ResetPosition(){
        var w=SystemParameters.WorkArea;
        Left=w.Right-Width-36;Top=w.Bottom-Height+4;
    }
    void Save(){
        if(test)return;
        pref.X=Left;pref.Y=Top;pref.Positioned=true;pref.OnTop=Topmost;pref.Quiet=agent.Quiet;
        if(!pref.Save()&&!shutdown)agent.Do(Now,Act.Greet,"这个文件夹无法保存设置。");
    }
    Point Pixels(Point pos){return PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(PointToScreen(pos));}
    void Press(object sender,MouseButtonEventArgs e){
        if(menu.IsOpen||editing||pressed)return;
        var p=Pixels(e.GetPosition(this));
        downX=prevX=p.X;downY=prevY=p.Y;pickX=Left;pickY=Top;pressed=surface.CaptureMouse();dragging=false;e.Handled=true;
    }
    void Follow(object sender,MouseEventArgs e){
        Point ptr=e.GetPosition(body.View);
        wantX=Agent.Clamp((ptr.X/pref.Size-.5)*2.75,-1,1);
        wantY=Agent.Clamp((ptr.Y/pref.Size-.44)*2.45,-1,1);
        if(!pressed)return;
        if(e.LeftButton!=MouseButtonState.Pressed){Finish(false);return;}
        var p=Pixels(e.GetPosition(this));double x=p.X-downX,y=p.Y-downY;
        if(!dragging&&x*x+y*y>=20){dragging=true;agent.BeginDrag(Now);bubble.Visibility=Visibility.Hidden;}
        if(dragging){agent.Move(Now,p.X-prevX,p.Y-prevY);Left=pickX+x;Top=pickY+y;}
        prevX=p.X;prevY=p.Y;
    }
    void Release(object sender,MouseButtonEventArgs e){if(pressed){Finish(true);e.Handled=true;}}
    void Finish(bool allowTap){
        bool moved=dragging;pressed=dragging=false;
        if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();
        if(moved){agent.EndDrag(Now);Fit();Save();}else if(allowTap)agent.Pet(Now);
    }
    internal void Draw(double now){
        double dt=Math.Max(0,now-previous);previous=now;
        double damp=1-Math.Exp(-dt*9);
        gaze+=(wantX-gaze)*damp;gazeY+=(wantY-gazeY)*damp;
        agent.Look(gaze,gazeY);
        var pose=agent.Tick(now);
        pose.Yaw+=pref.Rotation;
        body.Set(pose);
        shadow.Opacity=dragging?0:Math.Max(.18,1-pose.Lift*6);
        string line=agent.Text(now);
        if(inflight&&line.Length==0&&agent.Status=="在想怎么回答")line="在等本机模型…";
        bubble.Visibility=line.Length==0?Visibility.Hidden:Visibility.Visible;
        if(sentence.Text!=line)sentence.Text=line;
        int ms=dragging?25:agent.Resting?100:agent.Quiet&&agent.Current==Act.Idle?83:agent.Current==Act.Idle&&Math.Abs(gaze-wantX)+Math.Abs(gazeY-wantY)<.02?66:33;
        if(Math.Abs(timer.Interval.TotalMilliseconds-ms)>.1)timer.Interval=TimeSpan.FromMilliseconds(ms);
    }
    MenuItem Item(ItemsControl dest,string s,Action action,bool tick=false){
        var i=new MenuItem{Header=s,Padding=new Thickness(7,4,8,4),IsChecked=tick,FontSize=14};
        if(action!=null)i.Click+=delegate{action();};
        dest.Items.Add(i);return i;
    }
    internal void PopulateMenu(){
        menu.Items.Clear();
        var header=Item(menu,agent.Status,null);header.IsEnabled=false;header.FontWeight=FontWeights.Bold;
        Item(menu,"说句话…",delegate{Edit(false);});
        Item(menu,"跳一下",delegate{agent.Do(Now,Act.Leap,agent.Quiet?"":"嘿！");});
        if(body.Duration>0)Item(menu,"播放模型动作",delegate{agent.Do(Now,Act.Original,"");});
        Item(menu,agent.Resting?"叫醒":"去打盹",delegate{agent.Rest(Now,!agent.Resting);});
        var remind=Item(menu,agent.Due>Now?"剩余 "+Math.Ceiling(agent.Due-Now)+" 秒":"提醒我",null);
        Item(remind,"10 秒后试试",delegate{agent.StartTimer(Now,10);});
        foreach(int n in new[]{1,5,15,25,45}){int mins=n;Item(remind,mins+" 分钟后",delegate{agent.StartTimer(Now,mins*60);});}
        if(agent.Due>0)Item(remind,"取消计时",delegate{agent.StartTimer(Now,0);});
        menu.Items.Add(new Separator());
        Item(menu,"安静模式",delegate{agent.SetQuiet(Now,!agent.Quiet);Save();},agent.Quiet);
        Item(menu,"保持置顶",delegate{Topmost=!Topmost;Save();},Topmost);
        var display=Item(menu,"大小与方向",null);
        foreach(int px in new[]{158,202,248,320,410,500}){int v=px;Item(display,v+" px",delegate{ResizePet(v,true);},pref.Size==v);}
        display.Items.Add(new Separator());
        Item(display,"向左转 90°",delegate{pref.Rotation=(pref.Rotation-90)%360;Save();});
        Item(display,"向右转 90°",delegate{pref.Rotation=(pref.Rotation+90)%360;Save();});
        Item(display,"恢复初始大小和位置",delegate{pref.Rotation=0;ResizePet(248,false);ResetPosition();Save();});
        Item(menu,LocalModel.Valid(pref.Model)?"本地模型 · 已配置":"本地模型 · 未启用",delegate{Edit(true);});
        menu.Items.Add(new Separator());
        Item(menu,"退出",delegate{Close();});
    }
    internal bool HasClipMenu(){
        foreach(var o in menu.Items){var m=o as MenuItem;if(m!=null&&m.Header.ToString()=="播放模型动作")return true;}
        return false;
    }
    internal Window Editor(bool config){
        var w=new Window{Title=config?"本地模型":"说句话",FontFamily=UI,ShowInTaskbar=false,
           Width=365,SizeToContent=SizeToContent.Height,Background=Paint("#F7FAF5"),FontSize=14,Foreground=Paint("#173D34"),
           ResizeMode=ResizeMode.NoResize,Topmost=Topmost,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var main=new StackPanel{Margin=new Thickness(22,18,22,22)};w.Content=main;
        main.Children.Add(new TextBlock{Text=config?"连接本机 Ollama":"想说点什么？",FontSize=20,FontWeight=FontWeights.SemiBold});
        var hint=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,9,0,16),LineHeight=21,
          Foreground=Paint("#45655C"),Text=config?
            "填入已安装的本地模型名。留空即关闭。只在你发送时向 127.0.0.1:11434 传递这句话、角色设定和当前状态。请确认本机服务不会转发内容。":
            LocalModel.Valid(pref.Model)?"只发给本机模型 · "+pref.Model:"离线短句　试试“跳一下”“10 秒后提醒我”“晚安”"};
        main.Children.Add(hint);
        var input=new TextBox{Text=config?pref.Model:"",MaxLength=config?100:240,Padding=new Thickness(9),
            TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=Paint("#A6BEB4"),MaxHeight=100};
        main.Children.Add(input);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,17,0,0)};main.Children.Add(row);
        if(config){
            var clear=new Button{Content="关闭模型",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,10,0)};
            clear.Click+=delegate{pref.Model="";agent.SetQuiet(Now,agent.Quiet);Save();w.Close();};row.Children.Add(clear);
        }
        var send=new Button{Content=config?"保存":"发送",Padding=new Thickness(22,7,22,7),IsDefault=true,
            Background=Paint("#145F4C"),BorderThickness=new Thickness(0),Foreground=Brushes.White};
        row.Children.Add(send);
        w.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape)w.Close();};
        w.ContentRendered+=delegate{input.Focus();};
        send.Click+=delegate{
            string value=input.Text.Trim();
            if(config){
                if(value!=""&&!LocalModel.Valid(value)){hint.Text="请填写本地模型名，不填网址或密钥。";return;}
                pref.Model=value;agent.SetQuiet(Now,agent.Quiet);Save();
            }else{
                if(value==""){input.Focus();return;}
                if(LocalModel.Valid(pref.Model)&&inflight){hint.Text="上一句话还在等回应，请稍候。";return;}
                Chat(value);
            }
            w.Close();
        };
        return w;
    }
    void Edit(bool config){
        if(editing)return;
        editing=true;
        var w=Editor(config);w.Owner=this;
        w.Closed+=delegate{editing=false;};
        w.Show();w.Activate();
    }
    async void Chat(string input){
        if(!LocalModel.Valid(pref.Model)){agent.Offline(Now,input);return;}
        if(inflight)return;
        string state=agent.Status;
        string name=pref.Model,persona="你是一个好奇、温柔、有自己想法的小桌宠。说话简短，少用感叹号。";
        try{
            string path=FilePath.Combine(AppDomain.CurrentDomain.BaseDirectory,"persona.md");
            var f=new FileInfo(path);
            if(f.Exists&&f.Length<=8192&&(f.Attributes&FileAttributes.ReparsePoint)==0)
                persona=File.ReadAllText(path,Encoding.UTF8);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        bool hasClip=body.Duration>0;int ticket=agent.Await(Now);double until=Now+48;
        inflight=true;
        try{
            var work=Task.Run(()=>LocalModel.Ask(name,input,state,hasClip,persona));
            var completed=await Task.WhenAny(work,Task.Delay(46000));
            if(!shutdown)agent.Accept(Now,ticket,until,completed==work?await work:null);
        }catch(Exception){if(!shutdown)agent.Accept(Now,ticket,until,null);}
        finally{inflight=false;}
    }
}
