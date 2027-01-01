using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// An offline reactive planner with one interruptible goal and local decisions.
internal enum Act { Idle, Greet, Study, Original, Leap, Drag, Land, Dizzy, Nap, Stretch, Remind }
internal sealed class Agent {
    readonly Random dice;
    readonly bool head;
    readonly double clip;
    double began, duration, nextIdea, lastInput, lastTick, resumeUntil;
    double gazeX, gazeY, sway, spin, angle, lastMove=-9;
    int explores, pats;
    double lastPet=-1;
    Pose lastPose, origin;
    bool sampled;
    double transition=-10;
    bool restAfterDrag, ready;
    string note="";
    double until, waitingUntil;
    internal bool Quiet, ForcedSleep;
    internal int Context {get; private set;}
    internal Act Current {get; private set;}
    internal double Due {get; private set;}
    internal string Text(double now){return now<until?note:"";}
    internal double Energy {get;private set;}
    internal int Moments {get;private set;}
    internal double Curiosity {get;private set;}
    internal bool Resting { get{return Current==Act.Nap;} }
    internal string Status {
        get {
            if(Current==Act.Drag)return "正被拎着";
            if(Resting)return "打盹中";
            if(waitingUntil>lastTick)return "在想怎么回答";
            if(Due>0||ready)return "在帮你计时";
            if(Current==Act.Dizzy)return "有点晕";
            if(Quiet)return "安静陪伴";
            return Energy<.3?"想歇一会儿":Curiosity>.58?"左顾右盼":"在你身边";
        }
    }
    internal Agent(bool canLook,double seconds,int seed) {
        head=canLook;clip=seconds;dice=new Random(seed);Energy=.86;Curiosity=.41;nextIdea=7;
    }
    internal static double Clamp(double x,double lo,double hi){return Math.Max(lo,Math.Min(hi,x));}
    static double Smooth(double v){v=Clamp(v,0,1);return v*v*(3-2*v);}
    static double Window(double x,double a,double b,double c,double d){return Smooth((x-a)/(b-a))*(1-Smooth((x-c)/(d-c)));}
    void Show(double now,string msg,double life){note=msg;until=now+life;}
    void Start(Act a,double now,double len){
        if(sampled){origin=lastPose;transition=now;}
        began=now;Current=a;duration=len;
        if(a==Act.Study||a==Act.Original||a==Act.Leap)Curiosity*=.28;
    }
    void Stop(double now){ Start(Act.Idle,now,0); nextIdea=now+6+dice.NextDouble()*9; }
    void User(double now){
        Context++;lastInput=now;ForcedSleep=false;resumeUntil=0;restAfterDrag=false;
        note="";waitingUntil=0;nextIdea=now+7+dice.NextDouble()*7;
    }
    internal void Appear(double now){
        Start(Act.Greet,now,1.55);
        if(!Quiet)Show(now,"嗨。右键点我试试？",4.2);
    }
    internal void Pet(double now) {
        if(Current==Act.Drag)return;
        bool sleepy=Resting, wobbly=Current==Act.Dizzy;
        User(now);Energy=Clamp(Energy+.09,0,1);
        pats=lastPet>=0&&now-lastPet<4?pats+1:1;lastPet=now;Moments++;
        Start(wobbly?Act.Land:(pats%3==0?Act.Leap:Act.Greet),now,wobbly ? .82:1.35);
        if(!Quiet)Show(now,wobbly?"唔，站稳啦。":sleepy?"嗯？我醒了。":pats==2?"再摸一下？":pats%3==0?"抓到你啦！":Moments==1?"在呢。":"嗯哼！",2.65);
    }
    internal void SetQuiet(double now,bool val){
        bool keep=ForcedSleep;
        User(now);Quiet=val;ForcedSleep=keep;
        if(Current!=Act.Drag&&!keep)Stop(now);
        if(!val)Show(now,"我又可以说话啦。",2.3);
    }
    internal void Rest(double now,bool value){
        if(Current==Act.Drag)return;
        User(now);ForcedSleep=value;
        Start(value?Act.Nap:Act.Stretch,now,value?double.PositiveInfinity:1.65);
    }
    internal void StartTimer(double now,int seconds) {
        User(now);ready=false;Due=seconds>0?now+seconds:0;
        if(Current!=Act.Drag)Start(Act.Greet,now,1.1);
        Show(now,seconds>0?"记好啦，"+(seconds%60!=0?seconds+" 秒":(seconds/60)+" 分钟")+"后提醒你。":"计时取消啦。",3.2);
    }
    internal void BeginDrag(double now){
        bool asleep=ForcedSleep;var old=Current;
        User(now);restAfterDrag=asleep;
        if(old==Act.Study||old==Act.Original)resumeUntil=now+5;
        Start(Act.Drag,now,double.PositiveInfinity);
        spin=0;sway=0;lastMove=-10;
    }
    internal void Move(double now,double dx,double dy){
        if(Current!=Act.Drag||dx*dx+dy*dy<5)return;
        double a=Math.Atan2(dy,dx);
        double dt=now-lastMove;
        if(dt>=0&&dt<.21){
            double change=Math.Atan2(Math.Sin(a-angle),Math.Cos(a-angle));
            if(Math.Abs(change)<1.85)spin=spin*Math.Exp(-dt*.16)+change;
        } else spin=0;
        angle=a;lastMove=now;
        sway=Clamp(sway*.69+dx*.29,-17,17);
    }
    internal void EndDrag(double now) {
        if(Current!=Act.Drag)return;
        Context++;lastInput=now;
        bool dizzy=Math.Abs(spin)>Math.PI*2.35&&now-lastMove<.55;
        Start(dizzy?Act.Dizzy:Act.Land,now,dizzy?3.2:.8);
        if(dizzy){Energy=Math.Max(.08,Energy-.17);if(!Quiet)Show(now,"星星怎么在转呀…",2.65);}
    }
    internal void Look(double x,double y){gazeX=Clamp(x,-1,1);gazeY=Clamp(y,-1,1);}
    internal void Do(double now,Act requested,string msg){
        if(Current==Act.Drag)return;
        User(now);
        if(requested==Act.Original && clip==0)requested=Act.Study;
        double d=requested==Act.Original ? clip+.36 : requested==Act.Study ? 2.85 : 1.55;
        Start(requested,now,d);
        if(!String.IsNullOrEmpty(msg))Show(now,msg,Clamp(msg.Length*.185+1.75,2.8,8));
    }
    internal void Offline(double now,string message){
        string s=message.Trim();
        if(Regex.IsMatch(s,"^(安静|嘘|不要说话|小声点)[！。!~ ]*$")){SetQuiet(now,true);return;}
        if(Regex.IsMatch(s,"^(睡觉|休息|晚安|去睡吧)[！。!~ ]*$")){Rest(now,true);return;}
        if(Regex.IsMatch(s,"取消计时|取消提醒")){StartTimer(now,0);return;}
        var m=Regex.Match(s,@"^(?:请|帮我|提醒我|计时|定时| )*([0-9]{1,3})\s*(秒|分钟)(?:后|提醒我|提醒|计时|[。!！ ])*$");
        if(m.Success){
            int count=int.Parse(m.Groups[1].Value);
            int seconds=count*(m.Groups[2].Value=="秒"?1:60);
            if(seconds>=1&&seconds<=7200)StartTimer(now,seconds);
            else Do(now,Act.Greet,"我可以计时 1 秒到 120 分钟。");
            return;
        }
        if(Regex.IsMatch(s,"跳舞|表演|动作")&&clip>0)Do(now,Act.Original,"这个我练过。");
        else if(Regex.IsMatch(s,"跳|蹦"))Do(now,Act.Leap,"看好啦！");
        else if(Regex.IsMatch(s,"看看|好奇|找找|歪头"))Do(now,Act.Study,"哪边呀？");
        else if(Regex.IsMatch(s,"辛苦|累了|难过|伤心|抱抱"))Do(now,Act.Greet,"我在呢。一起歇一会儿吧。");
        else if(Regex.IsMatch(s,"你好|早安|早上好|嗨|在吗|hi|hello",RegexOptions.IgnoreCase))Do(now,Act.Greet,Moments>0?"在呀，刚才你还摸了我。":"你好呀。");
        else Do(now,Act.Study,"我会听“跳一下”“看看”“晚安”。");
    }
    internal int Await(double now){
        User(now);waitingUntil=now+47;
        Start(Act.Study,now,2.9);Show(now,"我想一下…",3.3);
        return Context;
    }
    internal bool Accept(double now,int ticket,double deadline,Reply result) {
        if(Context!=ticket)return false;
        waitingUntil=0;
        if(now>deadline||Current==Act.Drag||ForcedSleep)return false;
        if(result==null){Do(now,Act.Greet,"本机模型没有及时给出有效回应。");return false;}
        Do(now,result.Action,result.Say);return true;
    }
    internal Pose Tick(double now) {
        double dt=Clamp(now-lastTick,0,1.0);lastTick=now;
        Energy=Clamp(Energy+dt*(Resting ? .034:-.0037),0,1);
        Curiosity=Clamp(Curiosity+dt*(Resting ? .001:.034),0,1);
        if(Due>0&&now>=Due){ready=true;Due=0;}
        if(ready&&Current!=Act.Drag&&Current!=Act.Land&&Current!=Act.Dizzy) {
            ready=false;Context++;resumeUntil=0;waitingUntil=0;
            if(!ForcedSleep&&!Quiet)Start(Act.Remind,now,2.1);
            Show(now,"时间到啦。",8.0);
        }
        if(Current!=Act.Idle&&Current!=Act.Drag&&now-began>=duration) {
            if(Current==Act.Nap){Start(Act.Stretch,now,1.65);}
            else if((Current==Act.Land||Current==Act.Dizzy)&&restAfterDrag){
                restAfterDrag=false;ForcedSleep=true;Start(Act.Nap,now,double.PositiveInfinity);
            }
            else if((Current==Act.Land||Current==Act.Dizzy)&&now<resumeUntil&&!Quiet){
                resumeUntil=0;Start(Act.Study,now,2.85);
            }
            else Stop(now);
        }
        if(Current==Act.Idle&&now>=nextIdea&&now>=waitingUntil&&!Quiet){
            if(Energy<.24&&now-lastInput>25) Start(Act.Nap,now,19);
            else if(Curiosity>.52){
                explores++;
                Act action=explores%3==0&&clip>0 ? Act.Original:(explores%4==0?Act.Leap:Act.Study);
                Start(action,now,action==Act.Original?clip+.36:action==Act.Leap?1.55:2.85);
            }else nextIdea=now+4;
        }
        Pose pose=Animate(now,now-began);
        double amount=Smooth((now-transition)/(Current==Act.Land ? .095:.15));
        if(amount<1){
            double old=1-amount;
            pose.Yaw=pose.Yaw*amount+origin.Yaw*old;
            pose.Tilt=pose.Tilt*amount+origin.Tilt*old;
            pose.Nod=pose.Nod*amount+origin.Nod*old;
            pose.Height=pose.Height*amount+origin.Height*old;
            pose.Lift=pose.Lift*amount+origin.Lift*old;
            pose.Drift=pose.Drift*amount+origin.Drift*old;
            pose.HeadYaw=pose.HeadYaw*amount+origin.HeadYaw*old;
            pose.HeadTip=pose.HeadTip*amount+origin.HeadTip*old;
            pose.HeadNod=pose.HeadNod*amount+origin.HeadNod*old;
            if(pose.Blend==0)pose.Clip=origin.Clip;
            pose.Blend=pose.Blend*amount+origin.Blend*old;
        }
        lastPose=pose;sampled=true;return pose;
    }
    Pose Animate(double t,double age) {
        Pose p=new Pose();
        double breathe=Math.Sin(t*(Resting?1.55:2.5)), small=Quiet ? .46:1.0;
        p.Height=.010*breathe*small;
        double yaw=0,tip=0,bow=0;
        if(!Resting&&Current!=Act.Drag){yaw=8*gazeX*small;bow=4*gazeY*small;}
        double q=duration>0?Clamp(age/duration,0,1):0;
        double rise=Window(q,0,.22,.68,1);
        switch(Current){
            case Act.Greet:
                tip+=10*Window(q,0,.31,.62,.99);
                yaw+=5*rise;bow+=7*Math.Sin(q*Math.PI*2)*rise;
                p.Height+=.017*rise;break;
            case Act.Study:
                yaw+=-16*Window(q,0,.16,.33,.52)+18*Window(q,.35,.56,.78,1);
                tip+=6*Window(q,.03,.21,.3,.56)-9*Window(q,.43,.64,.8,1);
                bow+=3*rise;p.Drift=.022*Math.Sin(q*2*Math.PI)*rise;break;
            case Act.Original:
                p.Clip=Smooth((age-.08)/(clip+.2));
                p.Blend=Window(age,0,.16,duration-.19,duration);
                yaw*=1-p.Blend;bow*=1-p.Blend;break;
            case Act.Leap:case Act.Remind:
                double air=Clamp((age-.19)/.46,0,1);
                p.Lift=.104*4*air*(1-air);
                p.Height-=.068*Window(age,0,.11,.135,.24)+.056*Window(age,.6,.70,.72,.9);
                p.Height+=.022*Window(age,.18,.27,.38,.54);
                tip+=8*rise;bow-=6*rise;break;
            case Act.Drag:
                p.Tilt=sway*Math.Exp(-4*Math.Max(0,t-lastMove))+3*Math.Sin(age*6);
                p.Height+=.028*Smooth(age/.18);bow=7;tip=-p.Tilt*.41;break;
            case Act.Land:
                p.Height-=.068*Window(q,0,.11,.17,.48);p.Lift=.018*Window(q,.21,.43,.46,.74);
                bow=9*rise;break;
            case Act.Dizzy:
                p.Tilt=8*Math.Sin(age*6.4)*(1-q);yaw=13*Math.Cos(age*6.4)*(1-q);
                tip=p.Tilt*.6;bow=8*rise;break;
            case Act.Nap:
                double nap=Smooth(age/.7)*Smooth((duration-age)/.7);
                bow=14*nap;tip=-7*nap;p.Height-=.045*nap;break;
            case Act.Stretch:
                bow=-9*rise;p.Height+=.046*rise;tip=6*Math.Sin(q*Math.PI*2)*rise;break;
        }
        if(head){
            p.HeadYaw=yaw*.83;p.HeadTip=tip*.88;p.HeadNod=bow*.84;
            p.Yaw+=yaw*.17;p.Tilt+=tip*.12;p.Nod+=bow*.16;
        }else{
            p.Yaw+=yaw*.85;p.Tilt+=tip*.56;p.Nod+=bow*.56;
        }
        return p;
    }
}

internal sealed class Reply {
    internal string Say;
    internal Act Action;
    internal static Reply Parse(string text,bool clip) {
        if(String.IsNullOrEmpty(text)||text.Length>2048)return null;
        try{
            var o=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text);
            if(o==null||o.Count!=2||!o.ContainsKey("say")||!o.ContainsKey("action"))return null;
            string say=o["say"] as string,a=o["action"] as string;
            if(String.IsNullOrWhiteSpace(say)||say.Length>70||Regex.IsMatch(say,@"[\p{Cc}\u202a-\u202e\u2066-\u2069]"))return null;
            Act mode;
            switch(a){
                case "greet":mode=Act.Greet;break;
                case "look":mode=Act.Study;break;
                case "hop":mode=Act.Leap;break;
                case "clip":if(!clip)return null;mode=Act.Original;break;
                default:return null;
            }
            return new Reply{Say=say.Trim(),Action=mode};
        }catch(Exception){return null;}
    }
}

internal static class LocalModel {
    internal static bool Valid(string name){
        return !String.IsNullOrEmpty(name)&&name.Length<=100&&!name.StartsWith("sk-",StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(name,@"\A[A-Za-z0-9][A-Za-z0-9_.-]*(?:/[A-Za-z0-9][A-Za-z0-9_.-]*)?(?::[A-Za-z0-9][A-Za-z0-9_.-]*)?\z")&&!Regex.IsMatch(name,"cloud",RegexOptions.IgnoreCase);
    }
    internal static Reply Ask(string name,string prompt,string state,bool clip,string persona){
        if(!Valid(name)||prompt.Length>240)return null;
        string spec=persona+"\n当前状态为"+state+"。只返回 JSON，字段 say 是 50 字以内的纯文字，action 只能是 greet、look、hop"+(clip?"、clip":"")+"。greet 是问候，look 是好奇张望，hop 是跳跃，clip 是播放已有表演。只选可用动作。不能执行系统任务或设置提醒。";
        var json=new JavaScriptSerializer{MaxJsonLength=65536};
        string[] options=clip?new[]{"greet","look","hop","clip"}:new[]{"greet","look","hop"};
        var format=new{type="object",properties=new{say=new{type="string",minLength=1,maxLength=50},
            action=new{type="string",@enum=options}},required=new[]{"say","action"},additionalProperties=false};
        byte[] raw=Encoding.UTF8.GetBytes(json.Serialize(new{model=name,stream=false,format=format,
            options=new{num_ctx=4096,num_predict=128,temperature=.45},messages=new[]{
            new{role="system",content=spec},new{role="user",content=prompt}
        }}));
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:11434/api/chat");
        req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=45000;req.ReadWriteTimeout=45000;
        req.Method="POST";req.ContentType="application/json";req.ContentLength=raw.Length;
        try{
            using(var output=req.GetRequestStream())output.Write(raw,0,raw.Length);
            using(var res=(HttpWebResponse)req.GetResponse()){
                if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>65536)return null;
                using(var reader=new StreamReader(res.GetResponseStream(),Encoding.UTF8)){
                    char[] buffer=new char[65537];int n=reader.ReadBlock(buffer,0,buffer.Length);
                    if(n==buffer.Length)return null;
                    var data=json.Deserialize<Dictionary<string,object>>(new string(buffer,0,n));
                    var msg=(Dictionary<string,object>)data["message"];
                    return Reply.Parse(msg["content"] as string,clip);
                }
            }
        }catch(Exception){return null;}
    }
}
