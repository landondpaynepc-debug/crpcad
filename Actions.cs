using System.Text.RegularExpressions;using System;using System.IO;using System.Linq;using System.Collections.Generic;namespace Aether {public partial class Engine {
 internal bool OwnsAccess(Member m)=>Wire.Admin(m)&&db.Users.FirstOrDefault()?.User.Name==m.Name;
 Board Snapshot(Member m){
  bool civ=Wire.Civil(m),admin=Wire.Admin(m);
  var b=new Board{Server=community==null?null:new Community{Name=community.Name,Color=community.Color,Id=community.Id,Departments=community.Departments,Artwork=community.Artwork,Listed=community.Listed,CanManageAccess=OwnsAccess(m),Invite=OwnsAccess(m)?community.Invite:""},Now=Wire.Now,Version=B.Version,Me=m,Scenario=admin?B.Scenario:0};
  b.SecondFactor=!String.IsNullOrEmpty(db.Users.FirstOrDefault(v=>v.User.Name==m.Name)?.Seed);if(admin)b.Members=db.Users.Select(candidate=>candidate.User).ToList();
  var visible=B.Calls.Where(c=>Wire.See(m,c)).ToList();
  b.Calls=visible.Where(c=>c.Closed==0).Concat(visible.Where(c=>c.Closed!=0).OrderByDescending(c=>c.Closed).Take(300)).ToList();
  b.Records=B.Records.Where(x=>civ?x.Agency=="CIV"&&x.Owner==m.Name:x.Type!="Hearing"&&(Wire.Dept(m,x.Agency)||(x.Agency=="CIV"&&(m.Department=="PD"||m.Department=="SO")))).ToList();
  if(civ){
   b.Calls=b.Calls.Select(c=>new Incident{Id=c.Id,Time=c.Time,Agency=c.Agency,Address=c.Address,Kind=c.Kind,Detail=c.Detail,Dispatched=c.Dispatched,Closed=c.Closed}).ToList();
   return b;
  }
  // Other departments receive only the current broadcast, never incident access or notes.
  b.Signals=B.Calls.Where(c=>c.Signal100&&c.Emergency&&c.Closed==0&&!Wire.See(m,c)).Select(c=>
   new Incident{Id=c.Id,Time=c.Time,Agency=c.Agency,PanicSign=c.PanicSign,Address=c.NoFix?"Location unconfirmed":c.Address,NoFix=c.NoFix,Signal100=true}).ToList();
  AddRadioRoster(b,m);
  if(B.Clips!=null)b.Clips=B.Clips.Where(c=>Review(m,c)).ToList();
  b.Feed=practice?"PRACTICE":feed;b.Received=received;b.Anchors=practice?0:db.Anchors.Count;
  var ids=new HashSet<string>(visible.Select(c=>c.Id));
  b.Units=B.Units.Where(candidate=>Wire.Dept(m,candidate.Department)||ids.Contains(candidate.Call)).ToList();
  b.Rules=B.Rules.Where(p=>Wire.Dept(m,p.Agency)).ToList();
  b.Log=B.Log.Where(l=>admin||l.Call!=""&&ids.Contains(l.Call)||l.Call==""&&Wire.CanHear(m,l.Agency)).OrderByDescending(l=>l.Time).Take(1500).ToList();
  return b;
 }
 void Assign(Incident c,Unit candidate){
  var t=Wire.Now;candidate.Start=t;candidate.End=t+Wire.Eta(candidate,c,B.Rules.First(p=>p.Agency==candidate.Department))*60;
  if(!practice)candidate.Start=candidate.End=0;
  candidate.ToX=c.X;candidate.ToY=c.Y;candidate.Call=c.Id;candidate.State="En route";if(c.Dispatched==0)c.Dispatched=t;c.Rev++;candidate.Rev++;
 }
 void Status(Unit candidate,string state){
  long t=Wire.Now;candidate.X=(int)candidate.Px(t);candidate.Y=(int)candidate.Py(t);
  if(practice&&state=="On scene"){candidate.X=candidate.ToX;candidate.Y=candidate.ToY;}
  candidate.Start=candidate.End=0;candidate.State=state;if(state=="Available"||state=="Out of service"||state=="Game crash"||state=="Off duty")candidate.Call="";candidate.Rev++;
 }
 void Tick(){
  bool changed=false;
  foreach(var c in B.Calls.Where(c=>c.Closed==0&&c.Priority>1&&c.Escalate<=Wire.Now&&!B.Units.Any(candidate=>candidate.Call==c.Id))){
   c.Priority--;c.Rev++;c.Escalate=Wire.Now+600;Log("system",c.Agency,c.Id,"Escalated","Unassigned • P"+c.Priority);changed=true;
  }
  if(B.Scenario!=0){
   int stage=B.Calls.Count(c=>c.Time>=B.Scenario&&c.Owner=="[exercise]");
   if(stage<3&&Wire.Now>=B.Scenario+stage*45){
    var c=New(Wire.Agencies[new[]{0,2,3}[stage]],new[]{"Highway collision","Entrapment","Lane closure"}[stage],"Highway 55 • River bridge",new[]{"Simulated caller reports rollover.","Second caller reports a trapped passenger.","Debris covers both eastbound lanes."}[stage],451+stage*25,489,stage==2?2:1,"Housing","[exercise]");
    if(stage==2)B.Scenario=0;changed=true;
   }
  }
  if(AutoDispatch()||changed)Save();
 }
 public Reply Execute(Request r,string ip){
  try{
   Check(r!=null&&r.Op!=null,"Invalid request.");
   if(r.Op=="register"||r.Op=="setup"||r.Op=="login")return Auth(r,ip);
   lock(gate){
    Session session;
    if(!Sessions.TryGetValue(r.Token??"",out session)||session.Until<Wire.Now)return new Reply{Error="Session ended. Sign in again.",Expired=true};
    var m=session.Platform??db.Users.First(candidate=>candidate.User.Name==session.Name).User;
    if(session.Platform!=null)Check(r.Op!="enroll"&&r.Op!="confirm"&&r.Op!="unenroll","Use your normal membership to change two-step login.");Check(m.State=="Active","Account inactive.");
    session.Seen=Wire.Now;Heartbeat(session);
    if(r.Op=="idPhoto"){
     var person=B.Records.FirstOrDefault(i=>i.Id==r.Id&&i.Agency=="CIV"&&i.Type=="Character"&&i.HasPhoto);
     Check(person!=null&&(Wire.Civil(m)?person.Owner==m.Name:Wire.Admin(m)||m.Department=="PD"||m.Department=="SO")&&person.Revision==r.Rev&&Sessions.ContainsKey(r.Token),"Photo unavailable.");
     return new Reply{Info=db.IdPhotos?[person.Id]??""};
    }
    if(!Sessions.ContainsKey(r.Token))return new Reply{Expired=true,Error="Shift ended after disconnect. Sign in again."};
    if(r.Op=="logout"){if(session.ShiftStart>0){FinishShift(session,"Signed out");Save();}Sessions.Remove(r.Token);return new Reply();}
    if(community!=null&&(r.Op=="voice"||r.Op=="radio"))Check(session.ShiftStart>0,"Clock in before transmitting.");
    if(r.Op=="duty"||r.Op=="clockOut"||r.Op=="leaderboard"||r.Op.StartsWith("clip"))return Evidence(m,session,r);
    PurgeAudio();if(r.Op=="audio")return Receive(m,r);if(r.Op=="enroll"||r.Op=="confirm"||r.Op=="unenroll")return Security(m,r);
    if(!Wire.Civil(m)||r.Op=="create")SyncRoster();
    Tick();
    if(r.Op=="cadStatus")return CadStatus(m,session,r);
    if(r.Op=="dispatchCode")return DispatchCommand(m,session,r);
    if(r.Op=="gameKey"){
     Check(Wire.Admin(m)&&!practice,"Host administrator required.");
     Limit("game-key:"+m.Name,3);
     string key=Required(r.Key,128);
     Check(key.Length>=16&&Regex.IsMatch(key,@"^[a-zA-Z0-9_\-\.]+$"),"Enter a private server API key.");
     source.TryReplacement(key);
     Log(m.Name,"ADMIN","","ER:LC","Requested private server key validation");Save();
     return new Reply{Info="Checking credentials. Refresh the ER:LC panel in a few seconds."};
    }
    if(r.Op=="game"){Check(!Wire.Civil(m),"Staff only.");Limit("game:"+m.Name,10);return new Reply{Info=source.Get(m)};} if(r.Op=="poll"&&r.Version==B.Version)return new Reply();
    string info="";
    if(r.Op!="poll"){
     Limit("write:"+m.Name,100);
     info=r.Op=="panic"?Panic(m,session):Change(m,r);AutoDispatch();Save();
    }
    return new Reply{View=Wire.Copy(Snapshot(m)),Info=info,CommandTicket=r.Op=="voice"||r.Op=="radio"?session.CommandTicket:""};
   }
  }catch(Reject e){return new Reply{Error=e.Message};}
  catch(Exception){lock(gate){try{db=Wire.Read<Database>(File.ReadAllBytes(path));lastSerial=-1;}catch{Sessions.Clear();}return new Reply{Error="Request failed. Refresh and check host storage before retrying."};}}
 }
 void SetIdentity(Card person,Request r){
  Check(r.Portrait>=0,"Invalid portrait.");
  var input=r.Licenses??Array.Empty<string>();
  Check(input.Length<=Wire.LicenseTypes.Length&&input.Distinct().Count()==input.Length&&input.All(t=>Wire.LicenseTypes.Contains(t)),"Choose a valid license type only once.");
  var district=string.IsNullOrEmpty(r.Zone)?"":Choose(r.Zone,Wire.Zones);
  var licenses=Wire.LicenseTypes.Where(input.Contains).Select(t=>Wire.Permits(person).FirstOrDefault(i=>i.Type==t)??new CivilPermit{
    Type=t,Number="RP-"+Wire.LicenseCodes[Array.IndexOf(Wire.LicenseTypes,t)]+"-"+Guid.NewGuid().ToString("N").Substring(0,10).ToUpperInvariant(),Issued=Wire.Now
  }).ToArray();
  if(r.Identity!=null){
   Check(r.Identity.Length==13&&r.Identity.All(v=>v!=null&&v.Length<=90&&!v.Any(char.IsControl)),"Check character information.");
   Check(r.Identity[3]==""||DateTime.TryParseExact(r.Identity[3],"MM/dd/yyyy",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _),"Use MM/DD/YYYY for birth date.");
   Check(!r.Identity.Any(x=>Regex.IsMatch(x,@"^\d{3}-\d{2}-\d{4}$")),"Use fictional character information only.");
  }
  if(r.Photo!=null){
   db.IdPhotos??=new();
   if(r.Photo.Length>0){
    Check(r.Photo.Length==85336&&Regex.IsMatch(r.Photo,@"\A[A-Za-z0-9+/]+==\z")&&Convert.FromBase64String(r.Photo).Length==64000,"Invalid ID image.");
    Check(person.HasPhoto||B.Records.Count(i=>i.HasPhoto&&i.Owner==person.Owner)<12,"Maximum of twelve uploaded character photos per account.");
    db.IdPhotos[person.Id]=r.Photo;person.HasPhoto=true;
   }else{db.IdPhotos.Remove(person.Id);person.HasPhoto=false;}
  }
  if(r.Identity!=null)person.Identity=r.Identity;
  person.Licenses=licenses;person.Portrait=r.Portrait>0?r.Portrait:System.Security.Cryptography.RandomNumberGenerator.GetInt32(1,int.MaxValue);
  person.District=district;person.Revision++;
 }
 Card RegistrationOwner(string name,Request r){
  var person=B.Records.FirstOrDefault(v=>v.Agency=="CIV"&&v.Type=="Character"&&v.Owner==name&&
   (!string.IsNullOrEmpty(r.CharacterId)?v.Id==r.CharacterId:v.Key==r.Value));
  Check(person!=null,"Select one of your own characters.");return person;
 }
 string Change(Member m,Request r){
  bool admin=Wire.Admin(m),civ=Wire.Civil(m),dispatch=Wire.Dispatch(m);
  string n=m.Name,op=r.Op,a=r.Agency,reason=r.Text==null?"":r.Text.Trim();
  Check(reason.Length<=1600,"Entry is too long.");
  if(op=="member"){
   Check(admin,"Administrator access required.");
   var v=db.Users.Select(x=>x.User).FirstOrDefault(x=>x.Name==r.Name);
   Check(v!=null&&v.Name!=n,"Select a different member.");
   Check(r.Value=="Active"||r.Value=="Disabled","Choose a state.");
   string role=Choose(r.Role,Wire.Roles.Concat(new[]{"Civilian"}).ToArray());
   string dept=role=="Administrator"?"ALL":role=="Civilian"?"CIV":Choose(a,Wire.Agencies);
   string uid=role=="Field unit"&&r.Value=="Active"?(community!=null&&string.IsNullOrEmpty(r.Unit)?"":Required(r.Unit,12)):"";
   var live=B.Units.FirstOrDefault(i=>i.Id==uid&&i.Department==dept);
   if(uid!="")Check(live!=null&&(practice||live.GameId==r.GameId)&&!db.Users.Any(candidate=>candidate.User!=v&&candidate.User.State=="Active"&&(practice?candidate.User.Unit==uid:candidate.User.PlayerKey==live.GameId)),"Select an on-duty player not linked to another account.");
   Check(r.Version==db.Users.Count&&r.Key==v.State+"|"+v.Department+"|"+v.Role+"|"+v.Unit,"Roster changed. Reopen the member.");
   string old=v.State+" "+v.Role+" "+v.Department;
   v.State=r.Value;v.Role=role;v.Department=dept;v.Unit=uid;v.PlayerKey=live==null?"":live.GameId;Revoke(v.Name);
   Log(n,"ADMIN","","Access",v.Name+" • "+old+" → "+v.State+" "+role+" "+dept+" "+uid+" "+reason);
   return "Access updated for "+v.Name+".";
  }
  if(op=="align")return Align(m,r);
  if(op=="samples"){Check(practice&&admin&&B.Units.Count==0&&B.Records.Count==0,"Training units require a new practice session.");PopulateTraining();return "Practice scenario loaded.";}
  if(op=="exercise")Check(practice,"Training is unavailable on live servers.");
  if(op=="inventory")Check(practice,"The shared roster comes from ER:LC.");
  if(op=="inventory"||op=="policy"||op=="exercise"){
   Check(admin,"Administrator access required.");
   if(op=="exercise"){Check(B.Scenario==0,"Exercise already running.");B.Scenario=Wire.Now;Log(n,"ADMIN","","Exercise","Bridge collision • started");return "Three calls will arrive over 90 seconds.";}
   Choose(a,Wire.Agencies);Check(r.Crew>=1&&r.Crew<=20,"Crew size must be 1–20.");
   if(op=="policy"){
    var p=B.Rules.First(i=>i.Agency==a);Check(r.Priority>=5&&r.Priority<=75,"Speed must be between 5 and 75 mph.");
    string t=Required(r.Kind,180),s=Required(reason,400);Check(s.Split('|').Length<=8,"Use up to eight steps.");
    p.Crew=r.Crew;p.Speed=r.Priority;p.Types=t;p.Steps=s;
    Log(n,a,"","Response policy",t+" • "+s);return "Response policy saved.";
   }
   string id=Required(r.Unit,10).ToUpperInvariant();Check(Regex.IsMatch(id,@"^[A-Z0-9-]+$")&&!B.Units.Any(candidate=>candidate.Id==id),"Use a unique unit ID with letters, numbers or hyphens.");
   Check(r.X>=0&&r.X<=1000&&r.Y>=0&&r.Y<=1000,"Invalid map position.");
   B.Units.Add(new Unit{Id=id,Department=a,Type=Required(r.Kind,24),Crew=r.Crew,Zone=Choose(r.Zone,Wire.Zones),X=r.X,Y=r.Y});
   Log(n,a,"","Added unit",id+" • "+r.Kind);return "Unit added.";
  }
  if(op=="create"){
   Check(m.Role!="Field unit"&&(civ||Wire.Dept(m,a)),"Department access required.");
   if(civ)Check(B.Calls.Count(i=>i.Owner==n&&i.Closed==0)<3,"You already have three open calls.");
   PostalIndex.Apply(r,civ);
   var added=New(a,civ?"Civilian request":r.Kind,r.Address,reason,r.X,r.Y,civ?3:r.Priority,r.Zone,n);
   added.CivilianCall=civ;return added.Id;
  }
  if(op=="retire"){
   var item=B.Records.FirstOrDefault(x=>x.Id==r.Id);
   Check(!civ&&item!=null&&Wire.Dept(m,item.Agency)&&(admin||m.Role=="Supervisor"||item.Owner==n),"Author or supervisor required.");
   Check((item.Type=="BOLO"||item.Type=="Warrant")&&item.Cleared==0,"Alert is already cleared or unavailable.");
   item.Resolution=Required(reason,300);item.Cleared=Wire.Now;Log(n,item.Agency,"","Alert cleared",item.Id+"  "+item.Key+"  "+item.Resolution);return "Alert cleared.";
  }
  if(op=="hearing"){
   Check(civ,"Civilian calendars only.");
   var character=RegistrationOwner(n,r);
   var date=Required(r.Key,16);
   Check(DateTime.TryParseExact(date,"yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _),"Use YYYY-MM-DD and 24-hour time.");
   var title=Required(reason,200);
   var entry=new Card{Id="H-"+Guid.NewGuid().ToString("N").Substring(0,12),Agency="CIV",Type="Hearing",Key=date,Description=title,Owner=n,CharacterId=character.Id,Time=Wire.Now};
   B.Records.Add(entry);Log(n,"CIV","","Calendar entry created",entry.Id);return "Hearing added to your calendar.";
  }
  if(op=="hearingDone"){
   var e=B.Records.FirstOrDefault(x=>x.Id==r.Id&&x.Type=="Hearing"&&x.Owner==n);
   Check(civ&&e!=null&&e.Cleared==0,"Hearing unavailable.");e.Cleared=Wire.Now;Log(n,"CIV","","Calendar entry completed",e.Id);return "Marked complete.";
  }
  if(op=="civilEdit"||op=="linkVehicle"){
   string type=op=="civilEdit"?"Character":"Vehicle";
   var record=B.Records.FirstOrDefault(x=>x.Id==r.Id&&x.Agency=="CIV"&&x.Type==type&&x.Owner==n);
   Check(civ&&record!=null,"Only your own civilian records can be changed.");
   Check(record.Revision==r.Rev,"Registration changed. Reopen the record.");
   if(type=="Character"){
    var details=Required(reason,1400);
    var prior=string.Join(", ",Wire.Permits(record).Select(v=>v.Type));
    SetIdentity(record,r);record.Description=details;
    Log(n,"CIV","","Character updated",record.Id+" / licenses ["+prior+"] to ["+string.Join(", ",record.Licenses.Select(v=>v.Type))+"]");
   }else{
    var holder=RegistrationOwner(n,r);record.CharacterId=holder.Id;record.Subject=holder.Key;record.Revision++;
    Log(n,"CIV","","Registered owner updated",record.Id+" / "+holder.Id);
   }
   return "Registration updated.";
  }
  if(op=="record"){
   if(civ){a="CIV";Choose(r.Kind,new[]{"Character","Vehicle"});}
   else {Choose(a,Wire.Agencies);Check(Wire.Dept(m,a),"Department access required.");Choose(r.Kind,Wire.Forms(a));}
   string k=Required(r.Key,80),desc=Required(reason,1400);
   if(civ&&r.Kind=="Vehicle"){
    Check(Wire.IndexKey(k).Length>=2&&k.Length<=18,"Use a plate with 2–18 characters.");
    Check(!B.Records.Any(x=>x.Type=="Vehicle"&&Wire.IndexKey(x.Key)==Wire.IndexKey(k)),"This plate is already registered.");
    
    k=k.ToUpperInvariant();
   }
   if(civ&&r.Kind=="Character"){
    Check(Wire.IndexKey(k).Length>=2,"Enter a fictional character name.");
    Check(!B.Records.Any(x=>x.Type=="Character"&&x.Owner==n&&Wire.IndexKey(x.Key)==Wire.IndexKey(k)),"You have already registered that character.");
   }
   var card=new Card{Id="R-"+Guid.NewGuid().ToString("N").Substring(0,12),Agency=a,Owner=n,Key=k,Type=r.Kind,Description=desc,Time=Wire.Now};
   if(!civ&&!String.IsNullOrEmpty(r.Id)){Check(B.Calls.Any(x=>x.Id==r.Id&&Wire.See(m,x)&&x.Shared(a)),"Call not available.");card.Link=r.Id;}if(!civ&&!String.IsNullOrWhiteSpace(r.Value))card.Subject=Required(r.Value,80);
   if(civ&&r.Kind=="Character")SetIdentity(card,r);
   if(civ&&r.Kind=="Vehicle"&&(!string.IsNullOrWhiteSpace(r.Value)||!string.IsNullOrWhiteSpace(r.CharacterId))){
    var holder=RegistrationOwner(n,r);card.CharacterId=holder.Id;card.Subject=holder.Key;
   }
   B.Records.Add(card);Log(n,a,"","Record added",r.Kind+" • "+k);return "Record saved.";
  }
  Check(!civ,"Civilian accounts cannot access dispatch.");
  if(op=="radio"||op=="voice")return Transmit(m,r);
  if(op=="message"||op=="ptt"){
   Check(Wire.Dept(m,a),"Select your department.");
   Log(n,a,"",op=="ptt"?"Radio":"Message",Required(reason,400));return "";
  }
  var u=B.Units.FirstOrDefault(i=>i.Id==r.Unit);
  Check(op!="assign"&&op!="respond","Only automatic dispatch can assign units.");
  if(!practice&&u!=null&&op=="route")Check(u.GameId==r.GameId,"Roster changed. Select the unit again.");
  if(op=="check"){
   Choose(a,Wire.Agencies);Check(Wire.Dept(m,a),"Agency restricted.");
   Log(n,a,"","Records query",Choose(r.Kind,new[]{"Plate","Person","All records"})+" • "+Required(r.Key,80));return "";
  }
  if(op=="stop"||op=="assist"){
   Check(u!=null&&Wire.Dept(m,u.Department)&&(dispatch||m.Role=="Field unit"&&u.Id==m.Unit),"Unit access required.");
   Check(u.Rev==r.Rev,"Unit has changed. Refresh first.");
   if(op=="assist"){
    Limit("assist:"+n,3);
    Check(!B.Calls.Any(x=>x.Closed==0&&x.Kind=="Unit assistance • "+u.Id),"An assistance call is already active.");
    Check(u.Located,"Set the unit position before requesting backup.");
    var panic=New(u.Department,"Unit assistance • "+u.Id,Required(r.Address,100),Required(reason,400),(int)u.Px(Wire.Now),(int)u.Py(Wire.Now),1,u.Zone,n);
    panic.RequesterId=UnitIdentity(u);
    Log(n,u.Department,panic.Id,"Emergency alert",u.Id+" • "+reason);return panic.Id;
   }
   Check(u.State=="Available"&&String.IsNullOrEmpty(u.Call),"Unit must be available.");
   Check(u.Department=="PD"||u.Department=="SO","Law enforcement only.");
   string plate=Required(r.Key,18).ToUpperInvariant();
   var stop=New(u.Department,"Traffic stop",r.Address,"Plate "+plate+" • "+Required(reason,500),r.X,r.Y,3,r.Zone,n);
   Assign(stop,u);Status(u,"On scene");if(!u.Located){u.X=r.X;u.Y=r.Y;u.Source="Manual";}if(practice||u.Source=="Manual")u.Zone=stop.Zone;Log(n,u.Department,stop.Id,"Traffic stop",u.Id+" • "+plate+" • "+reason);return stop.Id;
  }
  if(op=="status"||op=="position"){
   Check(u!=null&&Wire.Dept(m,u.Department)&&(dispatch||m.Role=="Field unit"&&m.Unit==u.Id),"Unit access required.");
   Check(r.Rev==u.Rev,"Unit changed. Refresh before retrying.");
   string old=u.Call;
   if(op=="status"){
    string state=Choose(r.Value,Wire.States);Check(state!="En route"&&((state!="On scene"&&state!="Transport")||u.Call!=""),"Assign this unit to a call first.");
    ChangeUnitStatus(u,state);
   }else{
    Check(r.X>=0&&r.X<=1000&&r.Y>=0&&r.Y<=1000,"Invalid map position.");Check(u.Source!="ER:LC","This position is controlled by ER:LC.");u.X=r.X;u.Y=r.Y;u.Zone=District(u.X,u.Y);u.Source="Manual";u.Start=u.End=0;u.Rev++;
   }
   if(op=="position"&&old!="")B.Calls.First(i=>i.Id==old).Rev++;
   Log(n,u.Department,old,op=="status"?"Status":"Position",u.Id+" • "+(op=="status"?u.State:r.X+", "+r.Y)+" • "+(reason==""?"Manual update":reason));return "";
  }
  var c=B.Calls.FirstOrDefault(i=>i.Id==r.Id);
  Check(c!=null&&Wire.See(m,c)&&c.Closed==0,"Call unavailable.");
  if(op=="note"){Log(n,c.Agency,c.Id,"Note",Required(reason,1500));return "";}
  Check(dispatch||op=="close"&&c.Emergency&&c.Owner==n||op=="close"&&m.Role=="Field unit"&&B.Units.Any(i=>i.Id==m.Unit&&i.Call==c.Id&&i.Department==m.Department)&&B.Units.Count(i=>i.Call==c.Id)==1,"Only the assigned unit or a supervisor can close this call.");
  Check(c.Rev==r.Rev,"Another member changed this call. Review the updated board and try again.");
  string action="",detail="";
  if(op=="patch"||op=="route"){
   Check(c.Partners.Count>0,"Share this call with another department first.");
   detail=Required(reason,240);
   if(op=="patch"){
    Check(admin||m.Department==c.Agency,"Only a lead agency supervisor can change the patch.");
    c.Patched=!c.Patched;c.Routed="";action=c.Patched?"Patch opened":"Patch closed";detail=c.Agency+" + "+String.Join(" + ",c.Partners)+" • "+detail;
   }else{
    Check(c.Patched&&(admin||m.Role=="Supervisor")&&u!=null&&u.Call==c.Id&&Wire.Dept(m,u.Department),"Supervisors may route their own assigned field units only.");
    var routes=(c.Routed??"").Split('|').Where(v=>v!="").ToList();
    if(routes.Contains(u.Id)){routes.Remove(u.Id);action="Unit unpatched";}else{routes.Add(u.Id);action="Unit patched";}
    c.Routed=String.Join("|",routes);detail=u.Id+" • "+detail;
   }
  }else if(op=="share"){
   Choose(a,Wire.Agencies);Check(!c.Shared(a),"Already shared.");detail=a+" • "+Required(reason,240);c.Partners.Add(a);action="Mutual aid";
  }else if(op=="priority"){
   Check(!c.Emergency,"Panic alerts stay at priority one until cleared.");
   Check(r.Priority>=1&&r.Priority<=4,"Invalid priority.");detail="P"+c.Priority+" → P"+r.Priority+" • "+Required(reason,240);c.Priority=r.Priority;c.Escalate=Wire.Now+600;action="Priority";
  }else if(op=="alarm"){
   Check(c.Agency=="FIRE"&&c.Alarm<5,"Alarm unavailable.");detail=Required(reason,300);c.Alarm++;action="Alarm "+c.Alarm;
  }else if(op=="step"){
   var rules=B.Rules.First(p=>p.Agency==c.Agency);Choose(r.Value,rules.Steps.Split('|'));Check(!c.Tasks.Split('|').Contains(r.Value),"Step already completed.");c.Tasks+="|"+r.Value;action="Checklist";detail=r.Value;
  }else if(op=="close"){
   detail=Choose(r.Value,Wire.Outcomes(c.Agency))+" • "+Required(reason,800);c.Outcome=detail;c.Closed=Wire.Now;if(c.Patched){c.Patched=false;c.Routed="";Log(n,c.Agency,c.Id,"Patch closed","Incident closed");}
   foreach(var assigned in B.Units.Concat(db.Parked??new List<Unit>()).Where(i=>i.Call==c.Id))Status(assigned,"Available");action="Closed";
  }else throw new Reject("Unsupported operation.");
  c.Rev++;Log(n,c.Agency,c.Id,action,detail);return "";
 }
}
}
