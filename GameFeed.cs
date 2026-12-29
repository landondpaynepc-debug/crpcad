using System;
using System.Net;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;
using System.Globalization;
namespace Aether {
public static class GameFeed {
 public class Server {public string Name;public int CurrentPlayers,MaxPlayers;public Player[] Players;}
 public class Player {
  public string PlayerName,Identifier,Team,Callsign,Place,Identity;
  public double? X,Z;
  public string Username {get{return (PlayerName??Identifier??"").Split(':')[0];}}
  public string Key {get{return Identity??(Identifier??Username).Split(':').Last().ToLowerInvariant();}}
 }
 public static string Team(string s){
  switch(Wire.IndexKey(s)){
   case "PD":case "POLICE":case "POLICEDEPARTMENT":case "RCPD":case "RIVERCITYPOLICE":return "PD";
   case "SO":case "SHERIFF":case "SHERIFFS":case "SHERIFFSOFFICE":case "SHERIFFSDEPARTMENT":case "LCSO":return "SO";
   case "FIRE":case "FIREFIGHTER":case "FIRERESCUE":case "FIREANDRESCUE":case "FIREDEPARTMENT":case "EMS":return "FIRE";
   case "DOT":case "TRANSPORTATION":case "DEPARTMENTOFTRANSPORTATION":return "DOT";default:return "";
  }
 }
 static XElement Child(XElement node,params string[] names){
  return node==null?null:node.Elements().FirstOrDefault(e=>names.Contains(e.Name.LocalName,StringComparer.OrdinalIgnoreCase));
 }
 static string Field(XElement node,params string[] names){
  var e=Child(node,names);
  return e==null||e.HasElements||String.IsNullOrWhiteSpace(e.Value)?null:e.Value.Trim();
 }
 static double? Number(string s){
  double n;return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&Math.Abs(n)<=10000000?(double?)n:null;
 }
 static int CountOf(string s,int otherwise){int value;return Int32.TryParse(s,out value)?value:otherwise;}
 public static Server Parse(Stream stream){
  var limits=new XmlDictionaryReaderQuotas{MaxDepth=32,MaxStringContentLength=65536,MaxArrayLength=65536,MaxNameTableCharCount=65536};
  XElement root;
  using(var reader=JsonReaderWriterFactory.CreateJsonReader(stream,limits))root=XElement.Load(reader);
  root=Child(root,"Data")??root;
  var list=Child(root,"Players");if(list==null||(string)list.Attribute("type")!="array")throw new InvalidDataException("Missing Players array");
  var players=new List<Player>();var seen=new HashSet<string>();
  foreach(var e in list.Elements()){
   var info=Child(e,"Player");var loc=Child(e,"Location","Position","Coordinates");
   var coords=Child(loc,"Coordinates","Position")??loc??e;
   var name=Field(e,"Player","PlayerName","Username","Name")??Field(info,"Username","Name","PlayerName");
   var id=Field(e,"UserId","PlayerId","RobloxId")??Field(info,"UserId","Id");
   if(name==null||name.Length>100)throw new InvalidDataException();
   var parts=name.Split(':');if(parts.Length>1)id=parts.Last();
   var team=Field(e,"Team")??Field(Child(e,"Team"),"Name");
   if(team==null||parts[0].Length==0)throw new InvalidDataException();
   var key=String.IsNullOrWhiteSpace(id)?"name-"+parts[0].ToLowerInvariant():id;
   if(!seen.Add(key))throw new InvalidDataException();
   var place=Field(e,"Location")??Field(loc,"LocationName","BuildingName","StreetName","Name","Street","Location","District");
   var postal=Field(loc,"PostalCode","Postal");
   var p=new Player{PlayerName=parts[0],Identifier=name,Identity=key,Team=team,Callsign=Field(e,"Callsign","Call_sign","UnitNumber"),
    Place=((place??"")+(postal==null?"":"  #"+postal)).Trim(),
    X=Number(Field(coords,"X","CoordinateX","PositionX","CoordX")??Field(e,"CoordinateX","PositionX")),Z=Number(Field(coords,"Z","CoordinateZ","PositionZ","CoordZ")??Field(e,"CoordinateZ","PositionZ")??Field(coords,"Y","CoordinateY"))};
   players.Add(p);
  }
  var server=Child(root,"Server","ServerInfo")??root;
  int count=CountOf(Field(server,"CurrentPlayers","PlayerCount"),players.Count);
  if(count!=players.Count||players.Count>500)throw new InvalidDataException("Incomplete player list");
  return new Server{Name=Field(server,"Name","ServerName")??"ER:LC",Players=players.ToArray(),CurrentPlayers=count,MaxPlayers=CountOf(Field(server,"MaxPlayers"),0)};
 }
 public static string Describe(Server s,Member user){
  if(Wire.Civil(user))return "Staff only.";
  var names=(s.Players??new Player[0]).Where(p=>p!=null&&Team(p.Team)!=""&&Wire.Dept(user,Team(p.Team))).Select(p=>Team(p.Team)+"    "+(p.Callsign??"")+"    "+p.Username).ToArray();
  return s.Name+"    /    "+s.CurrentPlayers+" online\n\n"+(names.Length==0?"No matching department members on duty.":String.Join("\n",names));
 }
 static readonly object sync=new object();
 static string hostKey,error="";
 static long until,stamp,generation,serial;
 static bool refreshing;
 static Server snapshot;
 public static void Configure(string value){
  lock(sync){hostKey=value;generation++;serial++;snapshot=null;until=stamp=0;error="";refreshing=false;}
 }
#if TEST
 public static void Fixture(Server s,int age=0,bool failed=false){
  lock(sync){if(refreshing)throw new InvalidOperationException();snapshot=s;stamp=Wire.Now-age;serial++;error=failed?"Test interruption":"";}
 }
#endif
 public static Server Read(out long revision,out string status,out long received){
  lock(sync){
#if !TEST
   string key=hostKey??Environment.GetEnvironmentVariable("ERLC_SERVER_KEY");
   if(string.IsNullOrWhiteSpace(key)){status="OFFLINE";received=0;revision=serial;return null;}
   if(Wire.Now>=until&&!refreshing){
    refreshing=true;long current=generation;Task.Run(()=>Fetch(key,current));
   }
#endif
   revision=serial;received=stamp;
   bool valid=snapshot!=null&&Wire.Now-stamp<45;
   status=valid?(error==""?"ONLINE":"STALE"):error!=""||snapshot!=null?"SIGNAL LOST":"CONNECTING";
   return valid?snapshot:null;
  }
 }
 public static string Get(Member user){
  if(Wire.Civil(user))return "Staff only.";
  long v,t;string state;var s=Read(out v,out state,out t);
  lock(sync){
   if(state=="OFFLINE")return "No ER:LC key configured on this host. A host administrator can connect the server here or set ERLC_SERVER_KEY privately.";
   return state+(t>0?"   /   Last update "+Wire.Date(t).ToString("HH:mm:ss"):"")+"\n"+error+"\n"+(s!=null?Describe(s,user):"Waiting for a complete player list.");
  }
 }
 static void Fetch(string key,long current){
  Server result=null;string failure="";int delay=10;
  try{
   var req=(HttpWebRequest)WebRequest.Create("https://api.policeroleplay.community/v2/server?Players=true");
   req.Method="GET";req.Headers["Server-Key"]=key;req.UserAgent="AetherDispatchPro/17.2";req.AllowAutoRedirect=false;req.Timeout=8000;req.ReadWriteTimeout=8000;
   using(var res=(HttpWebResponse)req.GetResponse())using(var s=res.GetResponseStream())result=Parse(s);
  }catch(Exception ex){
   var web=ex as WebException;var res=web==null?null:web.Response as HttpWebResponse;
   delay=20;failure="No complete roster received. Check the server connection and API permissions.";
   if(res!=null){using(res){
    int code=(int)res.StatusCode;
    delay=code==401||code==403?90:code==429?Math.Max(60,Math.Min(3600,CountOf(res.Headers["Retry-After"],60))):20;
    failure="ER:LC returned HTTP "+code+". Check the key and server permissions. Retrying in "+delay+" s.";
   }}
  }finally{
   lock(sync){if(generation==current){
    if(result!=null){snapshot=result;stamp=Wire.Now;}
    error=failure;serial++;until=Wire.Now+delay;refreshing=false;
   }}
  }
 }
}
}



