using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace Aether {
public class Profile {public string TeamRole="";public string Email,User,Hash,Salt,Display="",Ban="";}
public class DirectoryData {
 public string Operator="";public List<string> Actions=new();
 public List<Profile> People=new();
 public List<Community> Worlds=new();
}
public partial class Engine {
 internal Reply EnterPlatform(string name,string role,string reason,string pin,string department=null){
  lock(gate){
   var cred=db.Users.FirstOrDefault(x=>x.User.Name==name);
   Check(cred?.User.State!="Disabled","Access disabled by this server.");
   if(!string.IsNullOrEmpty(cred?.Seed)){Limit("pin:"+name,8);VerifyPin(cred,pin);}
   Log(name,"ADMIN","",department==null?"Platform admin entry":department=="CIV"?"Platform civilian entry":"Platform field entry",role+" / "+reason);Save();
   var ticket=Issue(name);var session=Sessions[ticket];session.Until=Wire.Now+3600;
   session.Platform=new Member{Name=name,Department=department??"ALL",Role=department==null?"Administrator":department=="CIV"?"Civilian":"Field unit",TeamRole=role,State="Active"};
   return new Reply{Token=community.Id+"."+ticket};
  }
 }
 internal void RevokePlatform(string name){
  lock(gate){
   var keys=Sessions.Where(x=>x.Value.Name==name&&x.Value.Platform!=null).Select(x=>x.Key).ToArray();
   if(keys.Length==0)return;
   foreach(var key in keys){var session=Sessions[key];Sessions.Remove(key);FinishShift(session,"Platform role changed");}
   Log(name,"ADMIN","","Platform admin exit","Platform role changed");Save();
  }
 }
 internal Reply Inspect(string name,string reason,long since){
  lock(gate){
   if(reason!=null){Log(name,"ADMIN","","Platform CAD access",reason);Save();}
   if(since==B.Version)return new Reply();
   var view=new Board{
    Server=new Community{Id=community.Id,Name=community.Name,Color=community.Color,Departments=community.Departments},
    Version=B.Version,Now=Wire.Now,Received=received,Feed=feed,
    Units=B.Units,Calls=B.Calls.Where(x=>x.Closed==0).OrderBy(x=>x.Priority).ToList(),
    Members=db.Users.Select(x=>new Member{Name=x.User.Name,Role=x.User.Role,State=x.User.State,Department=x.User.Department,Unit=x.User.Unit}).ToList(),
    Log=B.Log.OrderByDescending(x=>x.Time).Take(250).Select(x=>new Entry{Time=x.Time,Who=x.Who,Agency=x.Agency,Action=x.Action,Call=x.Call,Text=x.Action=="Platform CAD access"?x.Text:""}).ToList()
   };
   return new Reply{View=Wire.Copy(view)};
  }
 }
 internal void LogoutMember(string name){lock(gate){bool active=Sessions.Values.Any(s=>s.Name==name&&s.ShiftStart!=0);Revoke(name);if(active)Save();}}
 internal Member SignedIn(string token){
  lock(gate){if(!Sessions.TryGetValue(token,out var session)||session.Until<Wire.Now)return null;return session.Platform??db.Users.First(x=>x.User.Name==session.Name).User;}
 }
 internal Member Membership(string name){lock(gate)return db.Users.FirstOrDefault(c=>c.User.Name==name)?.User;}
 internal void RefreshName(Community c){lock(gate){community=c;Save();}}
 internal Community Listing(string name){
  lock(gate){
   var cred=db.Users.FirstOrDefault(x=>x.User.Name==name);
   long now=Wire.Now;
   return new Community{Id=community.Id,Name=community.Name,Color=community.Color,Listed=community.Listed==true,
    State=cred?.User.State??"",Role=cred?.User.Role??"",NeedsPin=!string.IsNullOrEmpty(cred?.Seed),
    Online=Sessions.Values.Where(s=>s.Until>=now&&s.Seen>=now-90).Select(s=>s.Name).Distinct().Count()};
  }
 }
 internal Reply Join(Profile p,Request r,bool founder=false,bool invite=false,bool civilian=false){
  lock(gate){
   var cred=db.Users.FirstOrDefault(x=>x.User.Name==p.User);
   if(cred==null){
    Check(invite||founder||civilian,"Use an invite code to join.");
    bool civil=civilian||(!founder&&r.Role=="Civilian");
    var user=new Member{Name=p.User,Department=founder?"ALL":civil?"CIV":Choose(r.Agency,Wire.Agencies),Role=founder?"Administrator":civil?"Civilian":Choose(r.Role,Wire.Roles.Take(2).ToArray()),State=founder||civil?"Active":"Pending"};
    cred=new Credential{User=user,Hash="hub"};db.Users.Add(cred);
    Log(user.Name,"ADMIN","","Membership",user.Department+" / "+user.Role);Save();
   }
   Check(cred.User.State!="Disabled","Access disabled by this server.");
   if(!string.IsNullOrEmpty(cred.Seed)){Limit("pin:"+p.User,8);VerifyPin(cred,r.Code);}
   // A civilian can still apply for a department with the owner's code.
   if(invite&&Wire.Civil(cred.User)&&r.Role!="Civilian"){
    var role=Choose(r.Role,Wire.Roles.Take(2).ToArray());
    var dept=Choose(r.Agency,Wire.Agencies);
    Revoke(p.User);cred.User.Role=role;cred.User.Department=dept;cred.User.State="Pending";
    Log(p.User,"ADMIN","","Department request",dept+" / "+role);Save();
   }
   if(!civilian&&cred.User.State=="Pending")return new Reply{Info="Application pending administrator approval."};
   Log(p.User,"ADMIN","","Sign in",civilian?"Civilian":"Account");Save();
   var ticket=Issue(p.User);
   if(civilian&&!Wire.Civil(cred.User))
    Sessions[ticket].Platform=new Member{Name=p.User,Department="CIV",Role="Civilian",State="Active"};
   return new Reply{Token=community.Id+"."+ticket};
  }
 }
}
public sealed class Hub:IDisposable {
 readonly object gate=new(),io=new();
 readonly Dictionary<string,Engine> engines=new();
 readonly Dictionary<string,(Profile user,long expiry)> accounts=new();
 readonly Dictionary<string,(string server,long expiry)> inspections=new();
 void EndTicket(string key){accounts.Remove(key);inspections.Remove(key);}
 static readonly string[] TeamRoles={"Support","Developer","Core Team"};
 string Team(Profile p)=>data.Operator==p.User?"Owner":TeamRoles.Contains(p.TeamRole)?p.TeamRole:"";
 bool IsOperator(Profile p)=>Team(p)!="";
 bool Full(Profile p)=>Team(p) is "Developer" or "Core Team" or "Owner";
 readonly Dictionary<string,Queue<long>> limits=new();
 readonly string root,secret; DirectoryData data;
 public Hub(string path,string master){
  root=path;secret=master; Directory.CreateDirectory(root);
  string index=Path.Combine(root,"directory.json");
  data=File.Exists(index)?Wire.Read<DirectoryData>(File.ReadAllBytes(index)):new DirectoryData();
  foreach(var c in data.Worlds)Start(c);
 }
 void Save(string path,byte[] bytes){
  lock(io){File.WriteAllBytes(path+".tmp",bytes);
#if CLOUD
   SnapshotStore.Store(path+".tmp");
#endif
   File.Move(path+".tmp",path,true);}
 }
 void Commit(){Save(Path.Combine(root,"directory.json"),Wire.Write(data));}
 Engine Start(Community c){
  string folder=Path.Combine(root,c.Id);
  var engine=new Engine(folder,null,false){community=c,source=new GameFeed{Private=true}};
  string file=Path.Combine(folder,"feed.bin");
  var material=SHA256.HashData(Encoding.UTF8.GetBytes("feed-v1/"+secret+"/"+c.Id));
  engine.source.Accepted=value=>{
   using var aes=new AesGcm(material,16);
   byte[] body=Encoding.UTF8.GetBytes(value),buffer=new byte[28+body.Length];
   RandomNumberGenerator.Fill(buffer.AsSpan(0,12));
   aes.Encrypt(buffer.AsSpan(0,12),body,buffer.AsSpan(28),buffer.AsSpan(12,16));Save(file,buffer);
  };
  if(File.Exists(file)){
   try{using var aes=new AesGcm(material,16);var bytes=File.ReadAllBytes(file);var output=new byte[bytes.Length-28];
    aes.Decrypt(bytes.AsSpan(0,12),bytes.AsSpan(28),bytes.AsSpan(12,16),output);engine.source.Use(Encoding.UTF8.GetString(output));}
   catch(CryptographicException){Console.WriteLine("ERLC key needs re-entry.");}
  }
  engines.Add(c.Id,engine);return engine;
 }
 static void Require(bool ok,string msg){if(!ok)throw new Reject(msg);}
 void Rate(string id,int cap){
  if(!limits.TryGetValue(id,out var q)){q=new Queue<long>();limits[id]=q;}
  while(q.Count>0&&q.Peek()<=Wire.Now-60)q.Dequeue();
  Require(q.Count<cap,"Please wait a minute before trying again.");q.Enqueue(Wire.Now);
 }
 static string Label(string s,int max){
  s=(s??"").Trim();Require(s.Length>=2&&s.Length<=max&&!s.Any(char.IsControl),"Names must be 2 to "+max+" characters.");return s;
 }
 static Community Style(Community input){
  Require(input!=null&&input.Departments?.Length==4,"Enter all four department names.");
  Require(Regex.IsMatch(input.Color??"","^#[0-9a-fA-F]{6}$"),"Select a color.");
  return new Community{Name=Label(input.Name,30),Color=input.Color,Departments=input.Departments.Select(n=>Label(n,54)).ToArray()};
 }
 string JoinCode(string requested,string exclude=null){
  var code=(requested??"").Trim().ToUpperInvariant();
  if(code=="")code=Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
  Require(Regex.IsMatch(code,@"^[A-Z0-9_-]{4,24}$"),"Join codes need 4–24 letters, numbers, underscores or hyphens.");
  Require(!data.Worlds.Any(c=>c.Id!=exclude&&c.Invite==code),"That join code is taken.");
  return code;
 }
 Reply List(Profile p,string token=""){
  var cards=data.Worlds.Select(c=>engines[c.Id].Listing(p.User)).ToArray();
  var available=cards.Where(c=>c.State!="Disabled"&&(c.Listed==true||IsOperator(p)))
   .OrderByDescending(c=>c.Online).ThenBy(c=>c.Name).ToArray();
  return new Reply{Display=p.Display,Owner=data.Operator==p.User,TeamRole=Team(p),PlatformAdmin=IsOperator(p),
   Servers=cards.Where(c=>c.Role!="").ToArray(),Available=available,Token=token,Info=p.User};
 }
 Reply Authenticate(Request r,string ip){
  var email=(r.Email??"").Trim().ToLowerInvariant();
  Require(Regex.IsMatch(email,@"^[a-z0-9](?:[a-z0-9]|\.(?=[a-z0-9])){0,62}@gmail\.com$"),"Enter your Gmail address.");
  email=email.Split('@')[0].Replace(".","")+"@gmail.com";
  Require(r.Pass!=null&&r.Pass.Length>=10&&r.Pass.Length<=128,"Use a CAD password of 10 to 128 characters.");
  string user=(r.Name??"").Trim().ToLowerInvariant();
  bool create=r.Op=="signUp";Profile p;
  lock(gate){
   Rate("ip:"+ip,40);Rate("email:"+email,10);
   if(create){Rate("reg:"+ip,8);Require(Regex.IsMatch(user,@"^[a-z0-9][a-z0-9_.-]{2,19}$"),"Choose a 3-20 character username.");}
   p=data.People.FirstOrDefault(a=>a.Email==email);
  }
  string salt=p?.Salt??Wire.RandomKey(),hash=Engine.Hash(r.Pass,salt);
  lock(gate){
   if(create){
    Require(!data.People.Any(x=>x.Email==email||x.User==user),"Gmail address or username in use.");
    p=new Profile{Email=email,User=user,Salt=salt,Hash=hash};
    data.People.Add(p);try{Commit();}catch{data.People.Remove(p);throw;}
   }else Require(p!=null&&Engine.Same(p.Hash,hash),"Invalid Gmail address or CAD password.");
   Require(string.IsNullOrEmpty(p.Ban),"Account banned from AetherDispatch. Contact the platform owner.");
   foreach(var t in accounts.Where(v=>v.Value.expiry<Wire.Now).Select(x=>x.Key).ToList())EndTicket(t);
   var token=Wire.RandomKey();accounts[token]=(p,Wire.Now+3600);
   return List(p,token);
  }
 }
 Reply EditProfile(Profile p,Request r){
  string old=p.Display;
  p.Display=Label(r.Value,26);
  try{Commit();}catch{p.Display=old;throw;}
  return new Reply{Display=p.Display,Info="Profile saved."};
 }
 Reply Logo(Engine e,Request r){
  Require(r.Priority>=0&&r.Priority<=4,"Select an emblem.");
  var raw=Convert.FromBase64String(r.Value);
  Require(raw.Length>=33&&raw.Length<140000&&raw.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})&&raw.Skip(16).Take(8).SequenceEqual(new byte[]{0,0,0,160,0,0,0,160}),"Choose a supported logo.");
  var current=e.community;var next=Wire.Copy(current);
  next.Logos??=new string[5];next.Logos[r.Priority]=r.Value;next.Artwork=Guid.NewGuid().ToString("N");
  int index=data.Worlds.IndexOf(current);data.Worlds[index]=next;
  try{Commit();}catch{data.Worlds[index]=current;throw;}
  e.RefreshName(next);return new Reply{Info="Shared logo updated."};
 }
 Reply Platform(Profile p,Request r){
  if(r.Value=="activate"){
   Require(string.IsNullOrEmpty(data.Operator)&&Engine.Same(secret,r.Key),"Owner activation unavailable.");
   data.Operator=p.User;
   try{Commit();}catch{data.Operator="";throw;}
  }
  bool owner=data.Operator==p.User;
  Require(IsOperator(p),"Platform administrator required.");
  if(r.Value=="grant"||r.Value=="revoke"){
   Require(owner,"Only the platform owner can change administrators.");
   var target=data.People.FirstOrDefault(a=>a.User==r.Name);
   Require(target!=null&&target!=p&&string.IsNullOrEmpty(target.Ban),"Choose another active account.");
   bool grant=r.Value=="grant";
   var prior=Team(target);
   var next=grant?r.Role:"";
   Require(!grant||TeamRoles.Contains(next),"Choose Support, Developer or Core Team.");
   Require(prior==(r.Code??"")&&prior!=next,"Permissions changed. Refresh the list.");
   string reason=Label(r.Text,180);
   target.TeamRole=next;
   data.Actions.Add(Wire.Now+" / "+p.User+" / "+(prior==""?"Member":prior)+" to "+(grant?next:"Member")+" / "+target.User+" / "+reason);
   try{Commit();}catch{target.TeamRole=prior;data.Actions.RemoveAt(data.Actions.Count-1);throw;}
   foreach(var t in accounts.Where(a=>a.Value.user==target).Select(a=>a.Key).ToList())EndTicket(t);
   foreach(var e in engines.Values)e.RevokePlatform(target.User);
  }
  if(r.Value=="enterCAD"){
   Require(Full(p),"Support access is read-only.");
   Require(engines.TryGetValue(r.Id??"",out var engine),"Server unavailable.");
   var reason=Label(r.Text,180);
   data.Actions.Add(Wire.Now+" / "+p.User+" / Requested admin access / "+engine.community.Name+" ["+r.Id+"] / "+reason);
   try{Commit();}catch{data.Actions.RemoveAt(data.Actions.Count-1);throw;}
   return engine.EnterPlatform(p.User,Team(p),reason,r.Code);
  }
  if(r.Value=="inspect"||r.Value=="refreshCAD"){
   Require(engines.TryGetValue(r.Id??"",out var engine),"Server unavailable.");
   if(r.Value=="inspect"){
    var reason=Label(r.Text,180);
    data.Actions.Add(Wire.Now+" / "+p.User+" / Opened CAD / "+engine.community.Name+" ["+r.Id+"] / "+reason);
    try{Commit();}catch{data.Actions.RemoveAt(data.Actions.Count-1);throw;}
    var opened=engine.Inspect(p.User,reason,-1);
    inspections[r.Account]=(r.Id,Wire.Now+900);
    return opened;
   }
   Require(inspections.TryGetValue(r.Account,out var v)&&v.expiry>Wire.Now&&v.server==r.Id,"Access ended. Reopen this CAD from Servers.");
   return engine.Inspect(p.User,null,r.Version);
  }
  if(r.Value=="closeCAD"){inspections.Remove(r.Account);return new Reply();}
  if(r.Value=="")inspections.Remove(r.Account);
  if(r.Value=="ban"||r.Value=="unban"){
   Require(Full(p),"Support access is read-only.");
   var target=data.People.FirstOrDefault(a=>a.User==r.Name);
   Require(target!=null&&target!=p&&!IsOperator(target),"Platform staff cannot be banned. Remove admin access first.");
   var prior=target.Ban;
   target.Ban=r.Value=="ban"?Label(r.Text,180):"";
   data.Actions.Add(Wire.Now+" / "+p.User+" / "+r.Value+" / "+target.User+" / "+target.Ban);
   try{Commit();}catch{target.Ban=prior;data.Actions.RemoveAt(data.Actions.Count-1);throw;}
   if(r.Value=="ban"){
    foreach(var t in accounts.Where(a=>a.Value.user==target).Select(a=>a.Key).ToList())EndTicket(t);
    foreach(var e in engines.Values)e.LogoutMember(target.User);
   }
  }
  var people=data.People.Select(a=>new PlatformMember{TeamRole=Team(a),PlatformAdmin=IsOperator(a),PlatformOwner=data.Operator==a.User,Name=a.User,Banned=!string.IsNullOrEmpty(a.Ban),Reason=Full(p)?a.Ban:"",Count=engines.Values.Count(e=>e.Membership(a.User)!=null)}).ToArray();
  var servers=data.Worlds.Select(c=>new Community{Name=c.Name,Id=c.Id,Role=string.Join(", ",data.People.Where(a=>engines[c.Id].Membership(a.User)?.Role=="Administrator").Select(a=>a.User)),State=people.Count(x=>engines[c.Id].Membership(x.Name)!=null).ToString()}).ToArray();
  return new Reply{Info=p.User,People=people,Servers=servers,TeamRole=Team(p),Owner=owner,PlatformAdmin=true,History=Full(p)?data.Actions.AsEnumerable().Reverse().Take(200).ToArray():Array.Empty<string>()};
 }
 public Reply Handle(Request r,string ip){
  try{
   if(r.Op=="signIn"||r.Op=="signUp")return Authenticate(r,ip);
   Engine selected;
   lock(gate){
    if(r.Op=="platform"||r.Op=="profile"||r.Op=="servers"||r.Op=="newServer"||r.Op=="joinServer"||r.Op=="joinCivilian"||r.Op=="staffJoin"||r.Op=="openServer"||r.Op=="leaveHub"){
     Require(accounts.TryGetValue(r.Account??"",out var ticket)&&ticket.expiry>=Wire.Now,"Account session expired. Sign in again.");
     if(r.Op=="leaveHub"){EndTicket(r.Account);return new Reply();}
     var p=ticket.user;Rate("hub:"+p.User,30);
     Require(string.IsNullOrEmpty(p.Ban),"Access revoked.");
     if(r.Op=="platform")return Platform(p,r);
     if(r.Op=="profile")return EditProfile(p,r);
     if(r.Op=="servers")return List(p);
     if(r.Op=="newServer"){
      Require(engines.Values.Count(x=>x.Membership(p.User)?.Role=="Administrator")<5,"Maximum of five owned servers.");
      var c=Style(r.Server);c.Listed=r.Server.Listed==true;c.Id=Guid.NewGuid().ToString("N");c.Invite=JoinCode(r.Server.Invite);
      var e=Start(c);
      try{
       var result=e.Join(p,r,true);
       data.Worlds.Add(c);Commit();return result;
      }catch{data.Worlds.Remove(c);engines.Remove(c.Id);e.Dispose();throw;}
     }
     if(r.Op=="joinCivilian"||r.Op=="staffJoin"){
      Require(engines.TryGetValue(r.Id??"",out var target),"Server unavailable.");
      if(r.Op=="joinCivilian"){
       if(target.community.Listed!=true&&target.Membership(p.User)==null){
        Require(IsOperator(p),"Server is private.");
        return target.EnterPlatform(p.User,Team(p),"Server browser / civilian",r.Code,"CIV");
       }
       return target.Join(p,r,civilian:true);
      }
      Require(IsOperator(p),"Platform staff required.");
      if(Full(p)){r.Value="enterCAD";r.Text="Staff entry from server browser";return Platform(p,r);}
      Require(Wire.Agencies.Contains(r.Agency),"Choose a department.");
      return target.EnterPlatform(p.User,Team(p),"Server browser / "+r.Agency,r.Code,r.Agency);
     }
     bool invite=r.Op=="joinServer";
     if(invite){Rate("code:"+p.User,10);Rate("codes:"+ip,50);}
     var world=data.Worlds.FirstOrDefault(x=>invite?x.Invite==r.Access?.Trim().ToUpperInvariant():x.Id==r.Id);
     Require(world!=null,"No matching server. Check the join code.");
     return engines[world.Id].Join(p,r,false,invite);
    }
    var raw=(r.Token??"").Split('.');
    if(raw.Length!=2||!engines.TryGetValue(raw[0],out selected))return new Reply{Expired=true,Error="Sign in with the latest AetherDispatch client."};
    r.Token=raw[1];
    Require(!new[]{"register","setup","login","exercise","samples"}.Contains(r.Op),"Unsupported operation.");
    if(r.Op=="profileLive"||r.Op=="art"||r.Op=="logo"){
     var member=selected.SignedIn(r.Token);Require(member!=null,"Sign in again.");
     var profile=data.People.First(x=>x.User==member.Name);
     if(r.Op=="profileLive")return EditProfile(profile,r);
     if(r.Op=="logo"){Require(Wire.Admin(member),"Administrator required.");Rate("logo:"+member.Name,20);return Logo(selected,r);}
     return new Reply{Display=profile.Display,Servers=new[]{new Community{Logos=selected.community.Logos}}};
    }
    if(r.Op=="style"||r.Op=="linkOwner"){
     var check=selected.Execute(new Request{Token=r.Token,Op="poll",Version=-1},ip);
     Require(check.View!=null&&Wire.Admin(check.View.Me),"Administrator required.");
     if(r.Op=="linkOwner"){
      Require(data.Operator==check.View.Me.Name&&Engine.Same(secret,r.Key),"Activate platform owner access in Your servers first.");
      r.Op="gameKey";r.Key=Environment.GetEnvironmentVariable("ERLC_SERVER_KEY");
     }else{
      var next=Style(r.Server);var old=selected.community;
      next.Id=old.Id;next.Logos=old.Logos;next.Artwork=old.Artwork;
      next.Invite=old.Invite;next.Listed=old.Listed;
      if(selected.OwnsAccess(check.View.Me)){
       next.Invite=JoinCode(r.Value=="rotate"?"":r.Server.Invite,old.Id);
       next.Listed=r.Server.Listed??old.Listed;
      }else Require(r.Value!="rotate"&&string.IsNullOrEmpty(r.Server.Invite)&&r.Server.Listed==null,"Only the server owner can change access.");
      int index=data.Worlds.IndexOf(old);data.Worlds[index]=next;
      try{Commit();}catch{data.Worlds[index]=old;throw;}
      selected.RefreshName(next);return new Reply{Info="Server settings saved."};
     }
    }
   }
   return selected.Execute(r,ip);
  }catch(Reject e){return new Reply{Error=e.Message};}
  catch(Exception ex){Console.WriteLine("Request failed: "+ex.GetType().Name);return new Reply{Error="Unable to complete request. Check host storage."};}
 }
 public void Dispose(){foreach(var e in engines.Values)e.Dispose();}
}
}
