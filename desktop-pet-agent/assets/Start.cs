using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;

internal static class Start {
    static void Require(bool condition,string message) {
        if(!condition)throw new InvalidDataException(message);
    }
    static void Tests(Body b) {
        var bot=new Agent(b.CanLook,b.Duration,1);
        for(int i=0;i<=70;i++)bot.Tick(i*.1);
        bot.Tick(7.1);Require(bot.Current==Act.Study,"curiosity");
        bot.BeginDrag(7.5);bot.Tick(7.6);Require(bot.Current==Act.Drag,"interrupt");
        bot.EndDrag(7.9);bot.Tick(8.8);Require(bot.Current==Act.Study,"resume");
        bot.BeginDrag(9);bot.EndDrag(15);bot.Tick(16);
        Require(bot.Current==Act.Idle,"expired goal");
        bot.BeginDrag(16.1);
        for(int i=0;i<65;i++)bot.Move(16.2+i*.017,8*Math.Cos(i*.21),8*Math.Sin(i*.21));
        bot.EndDrag(17.35);Require(bot.Current==Act.Dizzy,"dizziness");
        bot.Pet(17.5);Require(bot.Current==Act.Land,"recovery");
        bot.StartTimer(20,10);bot.BeginDrag(26);bot.Tick(31);
        Require(bot.Current==Act.Drag&&bot.Due==0,"hold timer during drag");
        bot.EndDrag(32);bot.Tick(33);bot.Tick(33.1);
        Require(bot.Current==Act.Remind,"timer release");
        bot.Rest(36,true);bot.Tick(40);Require(bot.Resting,"nap");
        bot.BeginDrag(41);bot.EndDrag(42);bot.Tick(44);Require(bot.Resting,"return to sleep");
        bot.Pet(46);Require(!bot.Resting,"wake");
        bot.SetQuiet(48,true);bot.Tick(92);Require(bot.Current==Act.Idle&&bot.Text(92)=="","quiet");
        bot.SetQuiet(94,false);bot.Offline(95,"跳一下");Require(bot.Current==Act.Leap&&bot.Tick(95.42).Lift>.065,"hop");
        var good=Reply.Parse("{\"action\":\"look\",\"say\":\"咦？\"}",false);
        Require(good!=null&&good.Action==Act.Study,"reply");
        Require(Reply.Parse("{\"action\":\"clip\",\"say\":\"嗯\"}",false)==null,"unavailable action");
        Require(Reply.Parse("{\"action\":\"open\",\"say\":\"嗯\"}",true)==null,"unknown action");
        Require(Reply.Parse("{\"action\":\"hop\",\"say\":\"嗯\",\"x\":true}",true)==null,"extra fields");
        Require(!LocalModel.Valid("https://unavailable")&&!LocalModel.Valid("model-cloud")&&LocalModel.Valid("pet:small"),"name");
        int ticket=bot.Await(96);bot.BeginDrag(96.1);
        Require(!bot.Accept(96.3,ticket,110,good)&&bot.Current==Act.Drag,"stale reply");
        bot.EndDrag(97);ticket=bot.Await(98);
        Require(!bot.Accept(114,ticket,112,good),"timeout");
        ticket=bot.Await(115);Require(bot.Accept(116,ticket,129,good)&&bot.Text(116)=="咦？","accepted reply");
        bot.Offline(118,"晚安");Require(bot.Resting,"offline phrase");
        Pose sleeping=bot.Tick(120);
        Require(!double.IsNaN(sleeping.Height)&&sleeping.Height<-.025,"sleeping pose");
        bot.BeginDrag(120.01);Pose begin=bot.Tick(120.01);
        Require(Math.Abs(begin.Height-sleeping.Height)<.001,"smooth drag transition");
        bot.EndDrag(120.5);bot.Offline(121,"10秒后提醒我");Require(bot.Due==131,"phrase timer");
        bot.Offline(122,"取消计时");Require(bot.Due==0,"cancel timer");
        if(b.Duration>0){bot.Offline(123,"跳舞");Require(bot.Current==Act.Original,"original action");}
    }
    static void Verify(string folder,Body b) {
        Directory.CreateDirectory(folder);
        Tests(b);
        b.Set(new Pose());b.Capture(Path.Combine(folder,"preview.png"),560);
        var a=new Agent(b.CanLook,b.Duration,2);
        a.Do(0,Act.Study,"");b.Set(a.Tick(1.83));b.Capture(Path.Combine(folder,"look.png"),440);
        if(b.Duration>0){
            a.Do(3,Act.Original,"");b.Set(a.Tick(3.17+b.Duration*.34));
            b.Capture(Path.Combine(folder,"clip.png"),440);
        }
        var desk=new Desktop(b,true);
        desk.ResizePet(90,false);Require(desk.Width>=135&&desk.Height==231,"minimum size");
        desk.ResizePet(820,false);Require(desk.Height==621,"maximum size");
        desk.PopulateMenu();Require(desk.HasClipMenu()==(b.Duration>0),"menu");
        desk.Editor(true).Close();desk.Editor(false).Close();desk.Close();
        File.WriteAllText(Path.Combine(folder,"checks.json"),new JavaScriptSerializer().Serialize(new{
            preview=true,skeleton_look=b.CanLook,clip=b.Duration>0,
            tested="render, menus, autonomous behavior, gestures, sleep, timer, interrupt, resume, quiet, reply checks",
            model_check="offline parser only"}),new UTF8Encoding(false));
    }
    static void FrameSequence(string path,Body b){
        Directory.CreateDirectory(path);
        var a=new Agent(b.CanLook,b.Duration,3);
        for(int i=0;i<132;i++){
            double t=i/18.0;
            if(i==0)a.Do(t,Act.Greet,"");
            if(i==28)a.Do(t,Act.Study,"");
            if(i==46)a.BeginDrag(t);
            if(i>=46&&i<62)a.Move(t,12*Math.Sin((t-2.5)*7),-4);
            if(i==62)a.EndDrag(t);
            if(i==87)a.Do(t,b.Duration>0?Act.Original:Act.Leap,"");
            if(i==129)a.Do(t,Act.Idle,"");
            b.Set(a.Tick(t));b.Capture(Path.Combine(path,i.ToString("D3")+".png"),440);
        }
    }
    [STAThread]public static int Main(string[] args){
        bool cli=args.Length>0;
        try{
            var app=new Application();
            if(cli)app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            var b=new Body();
            if(args.Length==2&&args[0]=="--icon"){b.Capture(args[1],128);app.Shutdown();return 0;}
            if(args.Length==2&&args[0]=="--verify"){Verify(args[1],b);app.Shutdown();return 0;}
            if(args.Length==2&&args[0]=="--frames"){FrameSequence(args[1],b);app.Shutdown();return 0;}
            if(args.Length==1&&args[0]=="--window-test"){
                var w=new Desktop(b,true);
                w.Opacity=0;w.ShowInTaskbar=false;w.ShowActivated=false;w.Left=-20000;w.Top=-20000;
                int i=0;
                var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(52)};
                t.Tick+=delegate{
                    if(i==1)w.agent.Pet(.1);
                    if(i==4)w.agent.BeginDrag(.3);
                    if(i==8)w.agent.EndDrag(.5);
                    if(i==10)w.ResizePet(265,false);
                    if(i==12)w.PopulateMenu();
                    w.Draw(i*.063);
                    if(++i>=18){t.Stop();w.Close();app.Shutdown();}
                };
                t.Start();return app.Run(w);
            }
            if(cli)return 2;
            return app.Run(new Desktop(b,false));
        }catch(Exception e){
            if(cli){
                Console.Error.WriteLine(e.ToString());
                return 1;
            }
            MessageBox.Show("桌宠无法启动。请重新生成，或检查 Windows 桌面图形环境。\n"+e.Message,
                "Desktop Pet Agent",MessageBoxButton.OK,MessageBoxImage.Warning);return 1;
        }
    }
}
