using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Aether {
public class Anchor {public double X,Z;public int MapX,MapY;}
public partial class Engine {
 readonly bool practice;
 long lastSerial=-1;
 string feed="";long received;
 void PrepareFeed(){
  bool save=false;
  if(db.Anchors==null)db.Anchors=new List<Anchor>();
  if(db.Parked==null)db.Parked=new List<Unit>();
  if(db.PriorInventory==null)db.PriorInventory=new List<Unit>();
  foreach(var u in B.Units){
   if(String.IsNullOrEmpty(u.GameId)){db.PriorInventory.Add(u);Release(u,"Inventory archived");}
   else db.Parked.Add(u);
   save=true;
  }
  B.Units.Clear();
  foreach(var m in db.Users.Select(x=>x.User))if(!String.IsNullOrEmpty(m.Unit)){m.Unit="";save=true;}
  if(save)Save();
 }
 void Release(Unit u,string reason){
  foreach(var c in B.Calls.Where(c=>c.Closed==0&&(c.Id==u.Call||(c.Routed??"").Split('|').Contains(u.Id)))){
   c.Routed=String.Join("|",(c.Routed??"").Split('|').Where(s=>s!=u.Id));c.Rev++;
   Log("ER:LC",u.Department,c.Id,reason,u.Id+" released. Incident remains open.");
  }
  u.Call="";
 }
 static string Short(string s,int len){return (s??"").Substring(0,Math.Min((s??"").Length,len));}
 static string Sign(GameFeed.Player p,string dept){
  string sign=Short(Regex.Replace((p.Callsign??"").Trim().ToUpperInvariant(),"[^A-Z0-9-]",""),10);
  if(sign==""||sign=="NONE"||sign=="NA"||sign=="--"){
   var raw=Wire.IndexKey(p.Key);sign=dept+"-"+raw.Substring(Math.Max(0,raw.Length-5));
  }
  return sign;
 }
 static string UniqueSign(string sign,HashSet<string> used){
  var id=sign;int n=1;
  while(!used.Add(id))id=Short(sign,6)+"-"+(++n);
  return id;
 }
 static readonly string[] landmarks={"River City","High Rock Park","Springfield","Housing","Industrial","Farms","Airfield","County Jail","Liberty Way"};
 static readonly int[] mapX={570,483,285,277,750,609,355,773,564},mapY={670,139,667,527,248,331,238,583,688};
 static string District(int x,int y){
  int i=Enumerable.Range(0,6).OrderBy(k=>Math.Pow(mapX[k]-x,2)+Math.Pow(mapY[k]-y,2)).First();
  return Wire.Zones[i];
 }
 void Locate(Unit u){
  if(u.Raw&&db.Anchors.Count==2){
   var a=db.Anchors[0];var b=db.Anchors[1];
   double x=a.MapX+(u.WorldX-a.X)*(b.MapX-a.MapX)/(b.X-a.X);
   double y=a.MapY+(u.WorldZ-a.Z)*(b.MapY-a.MapY)/(b.Z-a.Z);
   if(x>=0&&x<=1000&&y>=0&&y<=1000){
    u.X=(int)Math.Round(x);u.Y=(int)Math.Round(y);u.Zone=District(u.X,u.Y);u.Source="ER:LC";return;
   }
  }
  if(u.Source=="Manual")return;
  u.X=u.Y=-1;u.Zone="";u.Source=u.Raw?"Align map":"No fix";
  var text=u.Place??"";int hash=text.LastIndexOf('#');
  if(hash>=0&&PostalIndex.Get(text.Substring(hash+1),out var px,out var py)){
   u.X=px;u.Y=py;u.Zone=District(px,py);u.Source="Postal";return;
  }
  for(int k=0;k<landmarks.Length;k++)if((u.Place??"").IndexOf(landmarks[k],StringComparison.OrdinalIgnoreCase)>=0){
   u.X=mapX[k];u.Y=mapY[k];u.Zone=District(u.X,u.Y);u.Source="Area";break;
  }
 }
 string Align(Member m,Request r){
  Check(Wire.Admin(m)&&!practice,"Host administrator required.");
  if(r.Value=="reset")db.Anchors.Clear();
  else{
   var u=B.Units.FirstOrDefault(i=>i.GameId==r.GameId&&i.Raw&&i.WorldX==r.WorldX&&i.WorldZ==r.WorldZ);
   Check(u!=null&&feed=="ONLINE","Position changed. Stop the player and reopen their unit.");
   Check(r.X>=0&&r.X<=1000&&r.Y>=0&&r.Y<=1000,"Click the player's known position on the map.");
   Check(db.Anchors.Count<2,"Reset alignment first.");
   if(db.Anchors.Count==1){
    var a=db.Anchors[0];
    Check(Math.Abs(a.X-u.WorldX)>1&&Math.Abs(a.Z-u.WorldZ)>1&&Math.Abs(a.MapX-r.X)>=100&&Math.Abs(a.MapY-r.Y)>=100,"Choose two points far apart on both axes.");
   }
   db.Anchors.Add(new Anchor{X=u.WorldX,Z=u.WorldZ,MapX=r.X,MapY=r.Y});
  }
  foreach(var u in B.Units)Locate(u);
  Log(m.Name,"ADMIN","","Map calibration",db.Anchors.Count+" reference points");return "Map alignment saved. "+db.Anchors.Count+" / 2 points.";
 }
 void SyncRoster(){
  if(practice)return;
  long serial,t;string state;var s=source.Read(out serial,out state,out t);
  if(lastSerial==serial&&feed==state)return;
  bool dirty=state!=feed;
  if(s==null){
   if(B.Units.Count!=0){
    db.Parked.AddRange(B.Units);B.Units.Clear();
    foreach(var m in db.Users.Select(x=>x.User))m.Unit="";
    dirty=true;
   }
  }else if(state!="STALE"||feed==""){
   var old=B.Units.Concat(db.Parked).ToList();
   var next=new List<Unit>();var used=new HashSet<string>();
   var players=s.Players.Where(p=>GameFeed.Team(p.Team)!="").OrderBy(p=>p.Key,StringComparer.Ordinal).ToList();
   foreach(var u in old){
    if(!players.Any(p=>p.Key==u.GameId&&GameFeed.Team(p.Team)==u.Department)){
     Release(u,"Off duty");Log("ER:LC",u.Department,"","Off duty",u.Id+" / "+u.Username);dirty=true;
    }
   }
   foreach(var p in players.OrderByDescending(p=>old.Any(u=>u.GameId==p.Key&&u.Department==GameFeed.Team(p.Team)&&u.Sign==Sign(p,u.Department)))){
    var dept=GameFeed.Team(p.Team);var sign=Sign(p,dept);
    var u=old.FirstOrDefault(i=>i.GameId==p.Key&&i.Department==dept);
    if(u==null){
     u=new Unit{Department=dept,GameId=p.Key,Type=dept=="PD"?"Patrol":dept=="SO"?"Deputy":dept=="FIRE"?"Fire / EMS":"Service",Crew=1,Rev=++db.Revision*1000};
     dirty=true;
    }
    var id=UniqueSign(u.Sign==sign?u.Id:sign,used);
    if(id!=u.Id){
     bool joined=String.IsNullOrEmpty(u.Id);
     if(!joined){
      foreach(var c in B.Calls.Where(c=>c.Id==u.Call)){
       c.Routed=String.Join("|",(c.Routed??"").Split('|').Select(v=>v==u.Id?id:v));c.Rev++;
      }
      u.Rev++;
     }
     Log("ER:LC",dept,u.Call,joined?"On duty":"Call sign",p.Username+" / "+id);dirty=true;
    }
    if(u.Username!=p.Username)dirty=true;
    int x=u.X,y=u.Y;string place=u.Place,source=u.Source;
    u.Id=id;u.Sign=sign;u.Username=Short(p.Username,32);u.Place=Short(p.Place,80);
    u.Raw=p.X.HasValue&&p.Z.HasValue;u.WorldX=p.X??0;u.WorldZ=p.Z??0;u.Start=u.End=0;
    Locate(u);next.Add(u);
    if(x!=u.X||y!=u.Y||source!=u.Source||place!=u.Place)dirty=true;
   }
   db.Parked.Clear();B.Units=next;SyncShiftUnits();
   foreach(var m in db.Users.Select(x=>x.User).Where(m=>m.Role=="Field unit")){
    var match=next.FirstOrDefault(u=>u.GameId==m.PlayerKey&&u.Department==m.Department);
    m.Unit=match==null?"":match.Id;
   }
  }
  if(dirty)Save();else if(t!=received)B.Version++;
  lastSerial=serial;feed=state;received=t;
 }
}
}
