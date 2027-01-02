using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
namespace Aether {
public class Member {public string TeamRole;public string PlayerKey="";public string Name="", Department="", Role="", State="", Unit="";}
public class Credential {public Member User;public string Hash,Salt,Seed; public long LastCode;}
public class Incident {
 public string Id="",Agency="",Kind="",Address="",Detail="",Owner="",Outcome="",Zone="",Tasks="";
 public string PanicSign=""; public bool NoFix,Signal100;
 public bool Emergency {get{return !string.IsNullOrEmpty(PanicSign);}}
 public string RequesterId="",LastCleared="";public List<string> Partners=new List<string>();
 public int Priority,Rev,X,Y,Alarm=1; public bool CivilianCall,Patched; public string Routed="";
 public long Time,Dispatched,Closed,Escalate;
 public bool Shared(string a){return a==Agency||Partners.Contains(a);}
}
public class Unit {
 public string GameId="",Username="",Sign="",Place="",Source="";
 public bool Raw;public double WorldX,WorldZ;
 public bool Located {get{return X>=0&&Y>=0;}}
 public string Id="",Department="",Type="",State="Available",Call="",Zone="";
 public int X,Y,Crew,Rev,ToX,ToY;
 public long Start,End;
 public double Axis(int a,int b,double t){return End<=Start?a:a+(b-a)*Math.Min(1,Math.Max(0,(t-Start)/(double)(End-Start)));}
 public double Px(double t){return Axis(X,ToX,t);}
 public double Py(double t){return Axis(Y,ToY,t);}
}
public class Entry {public bool Signal100;public string MessageId,Sender;public string AudioId;public long Time;public string Who="",Agency="",Call="",Action="",Text="";}
public class CivilPermit {public string Type,Number;public long Issued;}
public class Card {
 public int Portrait,Revision;
 public bool HasPhoto;
 public string[] Identity;
 public string District,CharacterId;
 public CivilPermit[] Licenses;
 public string Id="",Owner="",Type="",Key="",Description="",Agency="",Link="",Subject=""; public long Cleared;public string Resolution="";public long Time;}
public class Policy {public string Agency="",Types="",Steps="";public int Speed=32,Crew=1;}
public class PlatformMember {public string TeamRole;public bool PlatformAdmin,PlatformOwner;public string Name,Reason;public bool Banned;public int Count;}
public class Community {
 public bool? Listed; public bool CanManageAccess,NeedsPin; public int Online;
 public string Artwork="";
 public string[] Logos;
 public string Name="",Id="",Color="#133A78",Invite="",Role="",State="";
 public string[] Departments;
}
public class Board {
 public List<Incident> Signals=new();
 public List<RadioShift> RadioRoster=new();
 public Community Server;
 public List<Clip> Clips=new List<Clip>();
 public long Version,Now,Scenario,Received;
 public string Feed="";public int Anchors;
 public List<Member> Members=new List<Member>();
 public List<Incident> Calls=new List<Incident>();
 public List<Unit> Units=new List<Unit>();
 public List<Entry> Log=new List<Entry>();
 public List<Card> Records=new List<Card>();
 public List<Policy> Rules=new List<Policy>();
 public Member Me; public bool SecondFactor;
}
public class ShiftEntry {public string User,Department,Callsign;public long Start,Seen,End;}
public class ShiftTotal {public string Name; public long Seconds;public int Shifts;public bool Active;}
public class Database {
 public Dictionary<string,string> IdPhotos=new();
 public List<ShiftEntry> Shifts=new List<ShiftEntry>();
 public List<Unit> Parked,PriorInventory;
 public List<Anchor> Anchors;
 public int Revision;
 public List<Credential> Users=new List<Credential>();public Board Data=new Board();public int Sequence;}
public class Request {public long ShiftStart;public string[] Identity;public string Photo;public int Portrait;public string CharacterId;public string[] Licenses;public Community Server;public string Email="",Account="";public string GameId="";public double WorldX,WorldZ;
 public string Access="",Code="",Op="",Token="",Name="",Pass="",Key="",Agency="",Role="",Id="",Unit="",Kind="",Address="",Text="",Value="",Zone="";
 public int Priority,X,Y,Rev,Crew;public long Version;
}
public class Reply {public bool ShiftEnded; public string CommandTicket="";public Community[] Available;public string TeamRole;public bool PlatformAdmin;public string[] History;public int UploadOffset,BlockSize;public long ShiftStart,Elapsed;public ShiftTotal[] Ranking;public string Display="";public PlatformMember[] People;public bool Owner;public Community[] Servers;public string Error="",Token="",Info="";public Board View;public bool Expired;}
public static class Wire {
 public static byte[] Write<T>(T obj){using(var s=new MemoryStream()){new DataContractJsonSerializer(typeof(T)).WriteObject(s,obj);return s.ToArray();}}
 public static T Read<T>(byte[] data){using(var s=new MemoryStream(data))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(s);}
 public static T Copy<T>(T b){return Read<T>(Write(b));}
 public static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
 public static DateTime Date(long t){return DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime;}
 public static string RandomKey(){var b=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);return Convert.ToBase64String(b);}
 public static readonly string[] LicenseTypes={"Driver's license","Motorcycle","Commercial driver","Hunting","Fishing","Boating","Pilot"};
 public static readonly string[] LicenseCodes={"DL","MC","CDL","HNT","FSH","BOAT","AIR"};
 public static bool RegisteredTo(Card v,Card p){
  if(v==null||p==null||v.Type!="Vehicle"||p.Type!="Character"||v.Agency!="CIV"||p.Agency!="CIV"||v.Owner!=p.Owner)return false;
  return !string.IsNullOrEmpty(v.CharacterId)?v.CharacterId==p.Id:!string.IsNullOrWhiteSpace(v.Subject)&&IndexKey(v.Subject)==IndexKey(p.Key);
 }
 public static CivilPermit[] Permits(Card p)=>p?.Licenses??Array.Empty<CivilPermit>();
 public static string[] Agencies={"PD","SO","FIRE","DOT"};
 public static string[] Full={"Charlotte-Mecklenburg Police Department","Mecklenburg County Sheriff’s Office","Fire & Rescue","Transportation"};
 public static string[] Roles={"Field unit","Supervisor","Administrator"};
 public static string[] States={"Available","En route","On scene","Transport","Busy","Out of service"};
 public static string[] Zones={"River City","High Rock Park","Springfield","Housing","Industrial","Farms"};
 public static string[] Kinds(string a){
  switch(a){
   case "PD":return new[]{"Traffic collision","Disturbance","Burglary","Pursuit","Welfare check","Traffic stop","Suspicious activity"};
   case "SO":return new[]{"Search and rescue","Warrant service","Civil process","Jail transport","County patrol","Mutual aid"};
   case "FIRE":return new[]{"Structure fire","Medical emergency","Vehicle fire","Hazmat release","Rescue","Automatic alarm"};
   default:return new[]{"Lane closure","Disabled vehicle","Road hazard","Tow request","Work zone","Traffic control"};
  }
 }
 public static string[] Forms(string a){
  switch(a){
   case "PD":return new[]{"BOLO","Warrant","Citation","Written warning","Arrest report","Use of force","Pursuit report","Vehicle history","Person history"};
   case "SO":return new[]{"Warrant","BOLO","Citation","Written warning","Arrest report","Civil service","Prisoner transfer","Court date","Search plan"};
   case "FIRE":return new[]{"Pre-plan","Hydrant","Patient report","Hospital","Hazmat plan"};
   default:return new[]{"Closure","Recovery","Message sign","Traffic camera","Road condition"};
  }
 }
 public static string[] Outcomes(string a){return (a=="PD"?"RPT · Report taken|ARR · Arrest|GOA · Gone on arrival":a=="SO"?"SVC · Served|TRN · Transferred|LOC · Located":a=="FIRE"?"EXT · Extinguished|TRP · Transported|REF · Refusal":"CLR · Road clear|TOW · Towed|FIX · Repaired").Split('|').Concat(new[]{"CAN · Cancelled","UTL · Unable to locate"}).ToArray();}
 public static string IndexKey(string value){return new string((value??"").Where(Char.IsLetterOrDigit).Select(Char.ToUpperInvariant).ToArray());}
 public static bool Admin(Member m){return m.Role=="Administrator";}
 public static bool Civil(Member m){return m.Role=="Civilian";}
 public static bool Dispatch(Member m){return Admin(m)||m.Role=="Supervisor";}
 public static bool See(Member m,Incident c){return Civil(m)?c.CivilianCall&&c.Owner==m.Name:Admin(m)||c.Shared(m.Department);}
 public static readonly string[] Air={"LEO","PD","SO","FIRE","DOT"};
 public static bool CanHear(Member m,string a){return a=="LEO"?Dept(m,"PD")||Dept(m,"SO"):Dept(m,a);}
 public static bool Dept(Member m,string a){return !Civil(m)&&(Admin(m)||a==m.Department);}
 public static double Distance(Unit u,Incident c){return Math.Sqrt((u.X-c.X)*(u.X-c.X)+(u.Y-c.Y)*(u.Y-c.Y))/60;}
 public static int Eta(Unit u,Incident c,Policy p){return Math.Max(1,(int)Math.Ceiling(60*Distance(u,c)/p.Speed));}
 public static List<Unit> Suggest(Board b,Incident c,Member m){
  return b.Units.Where(u=>!c.NoFix&&u.Located&&c.Shared(u.Department)&&Dept(m,u.Department)&&u.State=="Available")
   .Where(u=>{var p=b.Rules.First(r=>r.Agency==u.Department);return u.Crew>=p.Crew&&p.Types.Split(',').Select(z=>z.Trim().ToLowerInvariant()).Contains(u.Type.ToLowerInvariant());})
   .OrderBy(u=>u.Department==c.Agency?0:1)
   .ThenBy(u=>u.Type==(c.Kind=="Medical emergency"?"Medic":c.Kind=="Structure fire"?"Engine":c.Kind=="Search and rescue"?"K9":c.Kind=="Tow request"?"Tow":"")?0:1)
   .ThenBy(u=>Eta(u,c,b.Rules.First(r=>r.Agency==u.Department))).ThenBy(u=>Distance(u,c)).ToList();
 }
}
class Reject:Exception {public Reject(string s):base(s){}}
class Session {public string RosterId="",LinkedGameId="",PendingState="",CommandTicket="",CommandChannel="";public long CommandUntil;public long Seen=Wire.Now;public Member Platform;public long ShiftStart;public string Sign="",Dept="";public string Name;public long Until;}
public partial class Engine:IDisposable {
 readonly object gate=new object();
 readonly Dictionary<string,Session> Sessions=new Dictionary<string,Session>();
 readonly Dictionary<string,Queue<long>> attempts=new Dictionary<string,Queue<long>>();
 internal GameFeed source=GameFeed.Default;
 internal Community community;
 readonly string path,setup;readonly FileStream lease;
 Database db;Board B {get{return db.Data;}}
 static void Check(bool ok,string msg){if(!ok)throw new Reject(msg);}
 static string Required(string x,int max){Check(!String.IsNullOrWhiteSpace(x)&&x.Length<=max,"Required field missing or longer than "+max+" characters.");return x.Trim();}
 static string Choose(string x,string[] choices){Check(choices.Contains(x),"Choose a valid option.");return x;}
 static string Name(string x){x=Required(x,26).ToLowerInvariant();Check(Regex.IsMatch(x,@"^[a-z0-9][a-z0-9_.-]{2,25}$"),"Use 3–26 letters, digits, dots, underscores or hyphens.");return x;}
 public Engine(string folder,string code,bool sandbox){
  practice=sandbox;Directory.CreateDirectory(folder);path=Path.Combine(folder,"cad.json");setup=code;
  lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
  try{
   if(File.Exists(path)){db=Wire.Read<Database>(File.ReadAllBytes(path));Check(db.Data!=null&&db.Users!=null,"Invalid database.");}
   else{Check(!File.Exists(path+".bak"),"Database missing. Restore backup first.");db=new Database();Seed(sandbox);Save();}
   RestoreShifts();
   if(!practice){
    if(db.PriorInventory==null&&B.Units.Count>0&&File.Exists(path))File.Copy(path,Path.Combine(folder,"before-roster-upgrade-"+Guid.NewGuid().ToString("N")+".json"),false);
    PrepareFeed();
   }
  }catch{lease.Dispose();throw;}
 }
 public bool NeedsSetup {get{lock(gate)return db.Users.Count==0;}}
 public void Dispose(){lease.Dispose();}
 public string SandboxSession(){lock(gate){Check(db.Users.Any(x=>x.User.Name=="instructor"&&x.Hash==null),"Not a training file.");return Issue("instructor");}}
 void Seed(bool demo){
  string[] types={"Patrol, Traffic, Supervisor","Deputy, K9, Air, Transport","Engine, Ladder, Medic, Rescue, Battalion","Service, Tow, Traffic"};
  string[] steps={"Confirm location|Check hazards|Assign cover|Record disposition","Verify jurisdiction|Confirm contact|Coordinate resources|Record return","Confirm occupancy|Establish command|Review staging|Record handoff","Confirm direction|Identify affected lanes|Arrange protection|Verify reopening"};
  for(int i=0;i<4;i++)B.Rules.Add(new Policy{Agency=Wire.Agencies[i],Speed=new[]{35,42,30,32}[i],Crew=i==2?2:1,Types=types[i],Steps=steps[i]});
  if(demo)db.Users.Add(new Credential{User=new Member{Name="instructor",Department="ALL",Role="Administrator",State="Active"}});
 }
 void PopulateTraining(){
  foreach(string row in ("P-21 PD Patrol 238 534 1 2|P-34 PD Patrol 664 161 2 1|T-08 PD Traffic 743 466 1 5|P-16 PD Patrol 557 716 2 4|S-12 SO Deputy 201 388 1 2|K-09 SO K9 686 327 1 5|AIR-1 SO Air 370 262 2 1|S-18 SO Transport 701 601 2 3|E-14 FIRE Engine 464 563 4 2|L-03 FIRE Ladder 496 598 3 0|M-07 FIRE Medic 356 720 2 4|B-01 FIRE Battalion 794 552 2 5|R-12 FIRE Rescue 271 756 3 4|E-05 FIRE Engine 484 299 4 1|D-42 DOT Service 326 471 1 2|W-06 DOT Tow 749 693 1 3|D-15 DOT Traffic 765 173 1 5").Split('|')){
   var p=row.Split(' ');B.Units.Add(new Unit{Id=p[0],Department=p[1],Type=p[2],X=int.Parse(p[3]),Y=int.Parse(p[4]),Crew=int.Parse(p[5]),Zone=Wire.Zones[int.Parse(p[6])]});
  }
  // Sample data is available only by explicit request in practice mode.
  var f=Example("FIRE",0,"Liberty Way • River City","Caller reports smoke from a second-floor window. Occupancy unknown. Access from Liberty Way.",582,652,1,0,198);
  var crash=Example("PD",0,"Highway 55  /  Eastbound","Two vehicles on the shoulder near the river bridge. Caller reports a blocked right lane. Injuries unknown.",497,462,1,3,134);
  Assign(crash,B.Units.First(i=>i.Id=="P-21"));Log("dispatch","PD",crash.Id,"Assigned","P-21 en route • Dispatch 1");
  Example("SO",0,"Springfield trailhead","Overdue hiker, last seen near the south trail.",274,657,2,2,103);
  var d=Example("DOT",0,"Industrial Way","Debris blocking the right lane.",755,255,3,4,410);
  Example("PD",4,"High Rock Park","Neighbor requesting a welfare check.",373,88,3,1,72);
  Example("FIRE",5,"Fairfax Road","Single detector activation. No smoke reported.",614,331,4,5,44);
  Assign(f,B.Units.First(x=>x.Id=="E-14"));Assign(d,B.Units.First(x=>x.Id=="D-42"));
  Log("dispatch","FIRE",f.Id,"Assigned","E-14 en route • Fire Ops 1");
  Log("E-14","FIRE",f.Id,"Radio","Copy. Approaching from Springfield.");
  B.Records.Add(new Card{Id="S-01",Time=Wire.Now-5230,Agency="CIV",Type="Character",Key="Jordan Lane",Description="License LC-80219 • Valid • River City",Owner="driver01"});
  B.Records.Add(new Card{Id="S-02",Time=Wire.Now-5200,Agency="CIV",Type="Vehicle",Key="7KX 412",Subject="Jordan Lane",Description="2022 Falcon sedan • Black • Registration current",Owner="driver01"});
  B.Records.Add(new Card{Id="S-03",Time=Wire.Now-4970,Agency="CIV",Type="Character",Key="Casey Reed",Description="License LC-31519 • Springfield",Owner="driver02"});
  B.Records.Add(new Card{Id="S-04",Time=Wire.Now-2830,Agency="PD",Type="Warrant",Key="Casey Reed",Description="Failure to appear • Municipal court • Ref LC-418",Owner="court"});
  B.Records.Add(new Card{Id="S-05",Time=Wire.Now-480,Agency="PD",Type="BOLO",Key="7KX 412",Description="Black Falcon sedan • Last seen near High Rock Park",Owner="P-34"});
  B.Records.Add(new Card{Id="S-06",Time=Wire.Now-220,Agency="SO",Type="BOLO",Key="4VD 921",Description="Silver pickup • Missing vehicle report near the farms",Owner="S-12"});
  B.Records.Add(new Card{Id="R-1",Time=Wire.Now,Agency="FIRE",Type="Pre-plan",Key="Liberty Way • River City",Description="Two floors • rear stair access • hydrant east of entry",Owner="instructor"});
 }
 Incident Example(string a,int k,string addr,string t,int x,int y,int p,int z,int age){
  var c=New(a,Wire.Kinds(a)[k],addr,t,x,y,p,Wire.Zones[z],"");c.Time-=age;B.Log.Last().Time=c.Time;return c;
 }
 Incident New(string a,string k,string addr,string text,int x,int y,int p,string z,string owner){
  Check(x>=0&&x<=1000&&y>=0&&y<=1000&&p>=1&&p<=4,"Invalid location or priority.");
  var c=new Incident{Id=DateTime.UtcNow.ToString("yyMMdd")+"-"+(++db.Sequence).ToString("D4"),Agency=Choose(a,Wire.Agencies),Kind=Required(k,56),Address=Required(addr,100),Detail=Required(text,1600),Owner=owner,X=x,Y=y,Priority=p,Zone=Choose(z,Wire.Zones),Time=Wire.Now,Escalate=Wire.Now+600};
  B.Calls.Add(c);Log(owner==""?"system":owner,a,c.Id,"Call received",c.Kind+" • "+addr);return c;
 }
 void Log(string who,string a,string id,string act,string txt){B.Log.Add(new Entry{Time=Wire.Now,Who=who,Agency=a,Call=id,Action=act,Text=txt});}
#if !CLOUD
 [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
 static extern bool MoveFileEx(string source,string dest,int flags);
 [System.Runtime.InteropServices.DllImport("bcrypt.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 static extern int BCryptOpenAlgorithmProvider(out IntPtr alg,string id,string provider,int flags);
 [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
 static extern int BCryptDeriveKeyPBKDF2(IntPtr alg,byte[] password,int pwLen,byte[] salt,int saltLen,ulong iterations,byte[] output,int len,int flags);
 [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
 static extern int BCryptCloseAlgorithmProvider(IntPtr alg,int flags);
#endif
 void Save(){
  B.Version++;var temp=path+".new";
  using(var s=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)){var buf=Wire.Write(db);s.Write(buf,0,buf.Length);s.Flush(true);}
  if(File.Exists(path))File.Copy(path,path+".bak",true);
#if CLOUD
  SnapshotStore.Store(temp);File.Move(temp,path,true);
#else
  if(!MoveFileEx(temp,path,9))throw new System.ComponentModel.Win32Exception();
#endif
  try{
   string daily=Path.Combine(Path.GetDirectoryName(path),"daily-"+DateTime.UtcNow.ToString("yyyyMMdd")+".json");
   if(db.Users.Count>0&&!File.Exists(daily)){File.Copy(path,daily);foreach(var f in Directory.GetFiles(Path.GetDirectoryName(path),"daily-????????.json").OrderByDescending(x=>x).Skip(7))File.Delete(f);}
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 string Issue(string n){var t=Wire.RandomKey();Sessions[t]=new Session{Name=n,Until=Wire.Now+43200};return t;}
 internal static string Hash(string pwd,string salt){
#if CLOUD
  return Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(pwd,Convert.FromBase64String(salt),600000,HashAlgorithmName.SHA256,32));
#else
  IntPtr alg;var pw=Encoding.UTF8.GetBytes(pwd);var s=Convert.FromBase64String(salt);var output=new byte[32];
  if(BCryptOpenAlgorithmProvider(out alg,"SHA256",null,8)!=0)throw new CryptographicException();
  try{if(BCryptDeriveKeyPBKDF2(alg,pw,pw.Length,s,s.Length,600000,output,32,0)!=0)throw new CryptographicException();return Convert.ToBase64String(output);}
  finally{Array.Clear(pw,0,pw.Length);BCryptCloseAlgorithmProvider(alg,0);}
#endif
 }
 internal static bool Same(string a,string b){if(a==null||b==null||a.Length!=b.Length)return false;int diff=0;for(int i=0;i<a.Length;i++)diff|=a[i]^b[i];return diff==0;}
 void Limit(string key,int count){
  if(!attempts.ContainsKey(key))attempts[key]=new Queue<long>();var q=attempts[key];
  while(q.Count>0&&q.Peek()<Wire.Now-60)q.Dequeue();
  Check(q.Count<count,"Too many attempts. Wait a minute and try again.");q.Enqueue(Wire.Now);
 }
 void Revoke(string name){foreach(var k in Sessions.Where(a=>a.Value.Name==name).Select(a=>a.Key).ToList()){FinishShift(Sessions[k],"Access revoked");Sessions.Remove(k);}}
 Reply Auth(Request r,string ip){
  string n=Name(r.Name);Check(r.Pass!=null&&r.Pass.Length>=10&&r.Pass.Length<=128,"Use a password of 10–128 characters.");
  string salt;Credential cred;
  lock(gate){
   Limit("ip:"+ip,35);Limit("login:"+n,8);if(r.Op!="login")Limit("reg:"+ip,10);
   cred=db.Users.FirstOrDefault(c=>c.User.Name==n);salt=r.Op=="login"&&cred!=null?cred.Salt:Wire.RandomKey();
   if(r.Op=="setup")Check(db.Users.Count==0&&setup!=null&&setup.Length>=24&&Same(setup,r.Key),"Setup is closed or the setup key is invalid.");
   else Check(db.Users.Count>0,"The host administrator must finish setup first.");
  }
  string h=Hash(r.Pass,salt??Wire.RandomKey());
  lock(gate){
   if(r.Op=="login"){
    Check(cred!=null&&db.Users.Contains(cred)&&Same(cred.Hash,h),"Invalid username or password.");
    Check(cred.User.Role!="Dispatcher"&&cred.User.Role!="Call taker","Dispatch is automated. Ask an administrator to update your member role.");
    Check(cred.User.State=="Active",cred.User.State=="Pending"?"Application pending administrator approval.":"Account disabled. Contact your administrator.");
    if(cred.User.Role=="Field unit"||cred.User.Role=="Supervisor")Check(AccessCode(cred.User.Department,r.Access),"Enter the correct Carolina Roleplay department code.");
    if(!String.IsNullOrEmpty(cred.Seed))VerifyPin(cred,r.Code); Log(n,"ADMIN","","Sign in","Shared console");Save();return new Reply{Token=Issue(n)};
   }
   Check(!db.Users.Any(u=>u.User.Name==n),"Username unavailable.");
   bool first=r.Op=="setup",civil=r.Role=="Civilian"&&!first;
   Check(first?db.Users.Count==0:db.Users.Count>0,"Setup state changed. Try again.");
   var m=new Member{Name=n,Department=first?"ALL":civil?"CIV":Choose(r.Agency,Wire.Agencies),State=first||civil?"Active":"Pending",Role=first?"Administrator":civil?"Civilian":Choose(r.Role,Wire.Roles.Take(2).ToArray())};
   if(!civil&&!first)Check(AccessCode(m.Department,r.Access),"Enter the correct Carolina Roleplay department code.");
   db.Users.Add(new Credential{User=m,Hash=h,Salt=salt});Log(n,"ADMIN","","Registered",m.Department+" • "+m.Role+" • "+m.State);Save();
   return new Reply{Token=m.State=="Active"?Issue(n):"",Info=m.State=="Pending"?"Registration sent. Sign in after administrator approval.":""};
  }
 }
}
}
