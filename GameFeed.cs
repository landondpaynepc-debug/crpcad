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
public class GameFeed {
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
    X=Number(Field(coords,"X","LocationX","CoordinateX","PositionX","CoordX")??Field(e,"CoordinateX","PositionX")),Z=Number(Field(coords,"Z","LocationZ","CoordinateZ","PositionZ","CoordZ")??Field(e,"CoordinateZ","PositionZ")??Field(coords,"Y","CoordinateY"))};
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
 public static readonly GameFeed Default=new GameFeed();
 public Action<string> Accepted;
 public bool Private;
 readonly object sync=new object();
 string hostKey,error="",validation="";
 long until,stamp,generation,serial;
 bool refreshing;
 Server snapshot;
 public static void Configure(string value){Default.Use(value);}
 public void Use(string value){
  lock(sync){hostKey=value;generation++;serial++;snapshot=null;until=stamp=0;error="";refreshing=false;}
 }
#if TEST
 public static void Fixture(Server s,int age=0,bool failed=false){Default.TestFeed(s,age,failed);}
 public void TestFeed(Server s,int age=0,bool failed=false){
  lock(sync){if(refreshing)throw new InvalidOperationException();snapshot=s;stamp=Wire.Now-age;serial++;error=failed?"Test interruption":"";}
 }
#endif
 public Server Read(out long revision,out string status,out long received){
  lock(sync){
#if !TEST
   string key=(hostKey??(Private?null:Environment.GetEnvironmentVariable("ERLC_SERVER_KEY")))?.Trim();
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
 public string Get(Member user){
  if(Wire.Civil(user))return "Staff only.";
  long v,t;string state;var s=Read(out v,out state,out t);
  lock(sync){
   if(state=="OFFLINE")return validation!=""?validation:"No ER:LC key connected. A server administrator can link this community below.";
   return validation+"\n"+state+(t>0?"   /   Last update "+Wire.Date(t).ToString("HH:mm:ss"):"")+"\n"+error+"\n"+(s!=null?Describe(s,user):"Waiting for a complete player list.");
  }
 }
 public void TryReplacement(string key){
  lock(sync){if(refreshing)throw new Reject("A roster check is running. Try again shortly.");
   refreshing=true;validation="Checking new key...";long current=generation;
   Task.Run(()=>Fetch(key,current,true));
  }
 }
 public static string Explain(int http,int code){
  switch(code){
   case 1001:return "ER:LC cannot reach the game server.";
   case 2000:case 2001:case 2002:return "Invalid or expired Server-Key. Replace it in ER:LC settings.";
   case 2004:return "ER:LC blocked the server key. Contact PRC support.";
   case 3002:return "Start the private game server first.";
   case 4000:return "Access denied. Review server API permissions and trusted IPs in the ER:LC dashboard.";
   case 4001:return "Rate limit reached.";
   case 9999:return "Restart the game server to update its API module.";
   default:return http==403||http==401?"Access denied. Check the private Server-Key and permissions in ER:LC.":"Roster temporarily unavailable.";
  }
 }
 void Fetch(string key,long current,bool replace=false){
  Server result=null;string failure="";int delay=10;
  try{
   var req=(HttpWebRequest)WebRequest.Create("https://api.erlc.gg/v2/server?Players=true");
   req.Method="GET";req.Accept="application/json";req.ContentType="application/json";req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;req.Headers["Server-Key"]=key;req.UserAgent="AetherDispatchPro/17.2.1";req.AllowAutoRedirect=false;req.Timeout=8000;req.ReadWriteTimeout=8000;
   using(var res=(HttpWebResponse)req.GetResponse())using(var s=res.GetResponseStream())result=Parse(s);
  }catch(Exception ex){
   var web=ex as WebException;var res=web==null?null:web.Response as HttpWebResponse;
   delay=20;failure="No complete roster received. Check the server connection and API permissions.";
   if(res!=null){using(res){
    int code=(int)res.StatusCode;
    delay=code==401||code==403?90:code==429?Math.Max(60,Math.Min(3600,CountOf(res.Headers["Retry-After"],60))):20;
    int reason=0;
    try{using(var reader=JsonReaderWriterFactory.CreateJsonReader(res.GetResponseStream(),new XmlDictionaryReaderQuotas{MaxDepth=8,MaxStringContentLength=2048})){reason=CountOf(Field(XElement.Load(reader),"code","errorCode"),0);}}catch{}
    failure="ER:LC HTTP "+code+(reason>0?"  /  "+reason:"")+". "+Explain(code,reason);
   }}
  }finally{
   lock(sync){if(generation==current){
    if(replace&&result!=null){
     try{Accepted?.Invoke(key);hostKey=key;validation="Server key accepted.";}
     catch{result=null;failure="Unable to save the key.";}
    }
#if CLOUD
    if(replace||serial<=1||error!=failure)Console.WriteLine("ERLC status: "+(result!=null?"roster accepted":failure));
#endif
    if(replace&&result==null){validation="New key not applied. "+failure;refreshing=false;}
    else{
    if(result!=null){snapshot=result;stamp=Wire.Now;}
    error=failure;serial++;until=Wire.Now+delay;refreshing=false;}
   }}
  }
 }
}
}





