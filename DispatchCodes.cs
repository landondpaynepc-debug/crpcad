using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Aether {
public static class DispatchCodes {
 // Shared by the local phrase recognizer, the guide, and the authoritative host.
 public static readonly Dictionary<string,string> Labels=new(){
  ["10-0"]="Game Crash",["10-2"]="Receiving well",["10-4"]="Affirmative",["10-6"]="Busy",["10-7"]="Out of Service",
  ["10-8"]="In Service",["10-9"]="Repeat",["10-11"]="Traffic Stop",
  ["10-11 Clear Verbal"]="Clear Verbal",["10-11 Clear Citation"]="Clear Citation",["10-11 Clear Arrest"]="Clear Arrest",
  ["10-13"]="Shots Fired",["10-14"]="For Your Information",["10-15"]="One Detained",
  ["10-20"]="Location",["10-21"]="Call by Phone",["10-22"]="Disregard",["10-23"]="Arrived on Scene",
  ["10-26"]="ETA",["10-27"]="Driver's License Check for Validity",["10-28"]="Vehicle License Plate Check",
  ["10-29"]="NCIC Warrant Check / Warrants",["10-32"]="Request Backup",
  ["10-32 33"]="Emergency Response",["10-32 88"]="Routine Response",
  ["10-41"]="Beginning Tour of Duty",["10-42"]="Ending Tour of Duty",["10-52"]="Request EMS",
  ["10-55"]="Intoxicated",["10-70"]="Foot Pursuit",["10-71"]="Request Supervisor at Scene",
  ["10-80"]="Vehicle Pursuit",["10-97"]="Enroute",["10-99"]="Officer in Distress (Extreme Emergency Only)",
  ["Code 5"]="High Risk Stop",["Code 9"]="At Station"
 };
 public static readonly Dictionary<string,string> Statuses=new(){
  ["10-0"]="Game crash",["10-6"]="Busy",["10-8"]="Available",["10-15"]="One detained",
  ["10-23"]="On scene",["10-70"]="Foot pursuit",["10-80"]="Vehicle pursuit",
  ["10-97"]="En route",["Code 5"]="High risk stop",["Code 9"]="At station"
 };
 public static string Label(string code)=>Labels.TryGetValue(code,out var label)?label:Incidents[code];
 public static string Ten(string state)=>state switch{
  "Off duty"=>"10-42","Out of service"=>"10-7","Transport"=>"TRANSPORT","Traffic stop"=>"10-11",
  _=>Statuses.FirstOrDefault(x=>x.Value==state).Key??"OOS"
 };
 public static readonly Dictionary<string,string> Incidents=new(){
  ["187"]="Homicide",["207"]="Kidnapping",["211"]="Robbery",["240"]="Assault",
  ["242"]="Battery",["245"]="Assault with a deadly weapon",["415"]="Disturbance",
  ["417"]="Brandishing a weapon",["459"]="Burglary",["487"]="Grand theft",
  ["488"]="Petty theft",["594"]="Vandalism"
 };
 public static bool EndsShift(string code)=>code=="10-7"||code=="10-42";
 public static string Parse(string message,string sign){
  if(string.IsNullOrWhiteSpace(message)||string.IsNullOrWhiteSpace(sign)||message.Length>128)return null;
  string input=Regex.Replace(message.Trim().TrimEnd('.','!').ToUpperInvariant(),@"[\s,]+"," ");
  const string command=@"(10[- ][0-9]{1,2}(?:[ -]+(?:(?:CODE )?(?:33|88)|CLEAR (?:VERBAL|CITATION|ARREST)))?|CODE[ -]*[59]|(?:PC|PENAL CODE|P C)?[ -]*[0-9]{3})";
  // A number by itself could be a callsign or postal. Require an explicit PC prefix.
  if(!Regex.IsMatch(input,@"^[0-9]{3}$")&&Regex.IsMatch(input,"^"+command+"$"))
   input=sign.ToUpperInvariant()+" "+input;
  var match=Regex.Match(input,@"^(?:DISPATCH )?(?:UNIT )?([A-Z0-9][A-Z0-9 -]*?) (?:TO DISPATCH )?(?:SHOW ME |I AM |GOING )?"+command+"$");
  if(!match.Success||Wire.IndexKey(match.Groups[1].Value)!=Wire.IndexKey(sign))return null;
  string code=match.Groups[2].Value.Trim();
  if(code.StartsWith("10-")||code.StartsWith("10 ")){
   code="10-"+Regex.Replace(code.Substring(3),@"[ -]+"," ").Replace(" CODE "," ");
   return Labels.Keys.FirstOrDefault(k=>string.Equals(k,code,StringComparison.OrdinalIgnoreCase));
  }
  if(code.StartsWith("CODE"))return "Code "+code[^1];
  code=code.Substring(code.Length-3);
  return Incidents.ContainsKey(code)?code:null;
 }
}

public partial class Engine {
 // An arbitrary spoken or typed callsign must never select another player's unit.
 Unit ShiftUnit(Member m,Session s,bool parked=false){
  if(s.ShiftStart==0)return null;
  IEnumerable<Unit> units=B.Units;
  if(parked&&db.Parked!=null)units=units.Concat(db.Parked);
  units=units.Where(u=>u.Department==s.Dept);
  if(practice)return units.FirstOrDefault(u=>u.Id==s.Sign);
  if(!string.IsNullOrEmpty(m.PlayerKey))return units.FirstOrDefault(u=>u.GameId==m.PlayerKey);
  if(!Wire.Dispatch(m))return null;
  var match=units.FirstOrDefault(u=>!string.IsNullOrEmpty(s.LinkedGameId)?u.GameId==s.LinkedGameId:u.Id==s.Sign);
  if(match==null||db.Users.Any(x=>x.User.PlayerKey==match.GameId&&x.User.Name!=m.Name))return null;
  if(Sessions.Values.Any(other=>other!=s&&other.ShiftStart>0&&other.LinkedGameId==match.GameId))return null;
  s.LinkedGameId=match.GameId;
  return match;
 }
 Member ShiftMember(Session s)=>s.Platform??db.Users.FirstOrDefault(x=>x.User.Name==s.Name)?.User;
 void SyncShiftUnits(){
  foreach(var s in Sessions.Values.Where(s=>s.ShiftStart!=0)){
   var m=ShiftMember(s);if(m==null)continue;
   var u=ShiftUnit(m,s);
   if(u==null)continue;
   if(s.PendingState!=""&&string.IsNullOrEmpty(u.Call)){
    if(u.State!=s.PendingState)Status(u,s.PendingState);
    s.PendingState="";
   }
  }
 }
 void AddRadioRoster(Board view,Member viewer){
  foreach(var s in Sessions.Values.Where(s=>s.ShiftStart>0&&Wire.Dept(viewer,s.Dept))){
   var m=ShiftMember(s);if(m==null)continue;
   var u=ShiftUnit(m,s);
   view.RadioRoster.Add(new RadioShift{Id=s.RosterId,Start=s.ShiftStart,Sign=s.Sign,Department=s.Dept,Unit=u?.Id??"",State=u?.State??s.PendingState,Self=s.Name==viewer.Name});
  }
 }
 void ChangeUnitStatus(Unit u,string state){
  string old=u.Call;
  Status(u,state);
  var previous=old==""?null:B.Calls.FirstOrDefault(i=>i.Id==old);
  if(previous==null)return;
  previous.Rev++;
  if(u.Call!="")return;
  previous.LastCleared=UnitIdentity(u);
  previous.Routed=string.Join("|",(previous.Routed??"").Split('|').Where(t=>t!=u.Id));
 }
 void MarkOffDuty(Session s){
  var m=ShiftMember(s);if(m==null)return;
  var u=ShiftUnit(m,s,true);
  if(u!=null)ChangeUnitStatus(u,"Off duty");
 }
 Reply CadStatus(Member actor,Session sender,Request r){
  Check(sender.ShiftStart>0&&Wire.Dept(actor,r.Agency),"Clock in with department access first.");
  var target=Sessions.Values.FirstOrDefault(x=>x.ShiftStart>0&&x.Sign==r.Unit&&x.Dept==r.Agency&&x.ShiftStart==r.ShiftStart&&x.RosterId==r.Id);
  Check(target!=null&&(sender==target||Wire.Dispatch(actor)),"Unit unavailable or restricted. Select the unit again.");
  var member=ShiftMember(target);
  Check(member!=null&&ShiftUnit(member,target)==null&&target.PendingState==r.Key,"Unit changed. Refresh before retrying.");
  Limit("write:"+actor.Name,100);
  Check(r.Value=="Available"||r.Value=="Busy"||r.Value=="Out of service","Choose a CAD status that does not require an assignment.");
  target.PendingState=r.Value;
  Log(actor.Name,target.Dept,"","Status",target.Sign+" / "+r.Value+" / CAD only");
  Save();
  return new Reply{View=Wire.Copy(Snapshot(actor)),Info=target.Sign+" / "+r.Value};
 }
 Reply DispatchCommand(Member m,Session s,Request r){
  Check(!Wire.Civil(m)&&s.ShiftStart!=0&&Wire.Dept(m,s.Dept),"Clock in before reporting a code.");
  Check(r.Unit==s.Sign&&s.ShiftStart==r.ShiftStart&&s.Dept==r.Agency,"Your shift changed. Repeat your callsign and code.");
  Check(s.CommandTicket!=""&&s.CommandTicket==r.Key&&s.CommandUntil>=Wire.Now,"Transmission expired. Repeat your callsign and code.");
  s.CommandTicket="";
  var code=DispatchCodes.Parse(r.Text,s.Sign);
  Check(code!=null,"Dispatch needs your callsign and a supported code.");
  var u=ShiftUnit(m,s);
  var sign=s.Sign;var dept=s.Dept;
  string call=u?.Call??"",answer;
  long elapsed=0;
  Check((u?.GameId??"")==r.GameId&&(u?.Id??"")==r.Id&&(u?.Rev??0)==r.Rev,"Roster or assignment changed. Repeat your code.");
  bool done=DispatchCodes.EndsShift(code);
  var assigned=B.Calls.FirstOrDefault(i=>i.Id==call&&i.Closed==0);
  bool mapped=u!=null&&u.Located&&(practice||feed=="ONLINE")&&Wire.Zones.Contains(u.Zone);
  string place=mapped?(!string.IsNullOrWhiteSpace(u.Place)?u.Place:u.Zone):"";
  if(place.Length>100)place=place.Substring(0,100);
  string location=mapped?place+".":"No current position. Advise location.";
  void Set(string state){
   if(u!=null){ChangeUnitStatus(u,state);s.PendingState="";}else s.PendingState=state;
  }
  string ack=sign+", copy "+code+". ";
  bool isStop=code=="10-11"||code.StartsWith("10-11 ");
  bool lawOnly=isStop||code=="10-27"||code=="10-28"||code=="10-29";
  // A valid report gets a radio reply even if dispatch cannot perform the action.
  if(lawOnly&&dept!="PD"&&dept!="SO"){
   answer=ack+"Law enforcement only. No change made.";
  }else if((code=="10-97"||code=="10-23")&&assigned==null){
   answer=ack+"No active assignment. Confirm your call with dispatch.";
  }else if(code=="10-11"&&assigned!=null){
   answer=ack+(assigned.Kind=="Traffic stop"?"Traffic stop already active. Advise plate and vehicle description.":"Clear your assignment before starting a traffic stop.");
  }else if(code=="10-11"&&!mapped){
   Set("Traffic stop");
   answer=ack+"Traffic stop. Advise location, plate and vehicle description. No mapped event created.";
  }else if(code.StartsWith("10-11 ")&&assigned==null&&(u?.State??s.PendingState)=="Traffic stop"){
   Set("Available");answer=ack+DispatchCodes.Label(code)+". In service.";
  }else if(code.StartsWith("10-11 ")&&(assigned?.Kind!="Traffic stop"||assigned.Agency!=dept||B.Units.Count(v=>v.Call==call)!=1)){
   answer=ack+"Only your own active traffic stop can be cleared by radio.";
  }else if(DispatchCodes.Incidents.TryGetValue(code,out var kind)){
   answer=sign+", copy penal code "+code+", "+kind+". "+(call!=""?"Added to your assigned call.":"Advise location and whether you need backup.");
  }else if(done){
   elapsed=FinishShift(s,"Radio "+code);
   answer=ack+DispatchCodes.Label(code)+". Signing you off.";
  }else if(DispatchCodes.Statuses.TryGetValue(code,out var state)){
   if(u==null||u.State!=state)Set(state);
   answer=ack+DispatchCodes.Label(code)+"."+(u==null?" CAD shift only. No linked unit.":"");
   if(code=="10-70"||code=="10-80")answer+=" Advise direction of travel and suspect description.";
  }else if(isStop){
   if(code=="10-11"){
    var stop=New(dept,"Traffic stop",place,sign+" reported a traffic stop by radio.",(int)u.Px(Wire.Now),(int)u.Py(Wire.Now),3,u.Zone,m.Name);
    Assign(stop,u);Status(u,"Traffic stop");call=stop.Id;
    answer=ack+"Traffic stop at "+place+". Advise plate and vehicle description.";
   }else{
    assigned.Outcome=DispatchCodes.Label(code);assigned.Closed=Wire.Now;assigned.Patched=false;assigned.Routed="";assigned.Rev++;
    Status(u,"Available");Log(m.Name,dept,call,"Closed",assigned.Outcome);
    answer=ack+"Traffic stop closed. "+assigned.Outcome+". In service.";
   }
  }else if(code=="10-99"){
   Panic(m,s);
   var emergency=B.Calls.First(i=>i.Emergency&&i.Owner==m.Name&&i.Closed==0);
   if(!emergency.Signal100){emergency.Signal100=true;emergency.Rev++;}
   call=emergency.Id;
   if(u?.State=="Available")Set("Busy");
   answer="Break, break. All units, 10-99. Signal 100 is in effect. Unit "+emergency.PanicSign+" / "+emergency.Agency+" in distress. "+
    (emergency.NoFix?"Location unconfirmed. Advise location.":emergency.Address+".")+" Immediate assistance requested.";
  }else if(code.StartsWith("10-32")||code=="10-52"||code=="10-13"){
   bool ems=code=="10-52",shots=code=="10-13";
   string agency=ems?"FIRE":shots&&dept!="SO"?"PD":dept;
   string subject=(ems?"EMS request":shots?"Shots fired":"Backup")+" / "+sign;
   var help=B.Calls.FirstOrDefault(x=>x.Owner==m.Name&&x.Kind==subject&&x.Closed==0);
   int priority=code=="10-32 88"?3:code=="10-32"?2:1;
   if(help==null){
    Limit("assist:"+m.Name,3);
    help=New(agency,subject,mapped?place:"Location unconfirmed",sign+" requests "+DispatchCodes.Label(code)+". "+location,
     mapped?(int)u.Px(Wire.Now):0,mapped?(int)u.Py(Wire.Now):0,priority,mapped?u.Zone:Wire.Zones[0],m.Name);
    help.RequesterId=u==null?m.PlayerKey:UnitIdentity(u);
    if(!mapped){help.NoFix=true;help.X=help.Y=-1;help.Zone="Unconfirmed";}
    if(agency=="PD"||agency=="SO")help.Partners.Add(agency=="PD"?"SO":"PD");
   }else{
    help.Priority=Math.Min(priority,help.Priority);help.Rev++;
    if(help.NoFix&&mapped){
     help.NoFix=false;help.X=(int)u.Px(Wire.Now);help.Y=(int)u.Py(Wire.Now);help.Address=place;help.Zone=u.Zone;
    }
   }
   call=help.Id;
   if((u?.State??s.PendingState)=="Available")Set("Busy");
   AutoDispatch();
   var responder=B.Units.FirstOrDefault(v=>v.Call==call);
   answer=ack+DispatchCodes.Label(code)+". "+(help.NoFix?"Advise location and repeat the request.":responder==null?"Queued for the next available unit.":"Unit "+responder.Id+" assigned.");
  }else{
   string repeat=code=="10-9"?B.Log.LastOrDefault(l=>l.Action=="Dispatch reply"&&l.Sender==m.Name&&l.Agency==s.CommandChannel&&l.Time>=s.ShiftStart)?.Text:null;
   answer=ack+(code switch{
    "10-2"=>"Receiving you loud and clear.",
    "10-4"=>"Affirmative.",
    "10-9"=>repeat??"No previous reply on this channel.",
    "10-14"=>"Go ahead with your information.",
    "10-20"=>location,
    "10-21"=>"Call by phone. Confirm contact details privately.",
    "10-22"=>"Disregard last transmission. No assignment changed.",
    "10-26"=>assigned==null?"No active assignment.":!mapped||assigned.NoFix?"No position for an estimate.":u.State=="On scene"?"Already on scene.":"Estimated arrival in "+Wire.Eta(u,assigned,B.Rules.First(p=>p.Agency==dept))+" minutes.",
    "10-27"=>"Enter a name or license number in CAD to check license validity.",
    "10-28"=>"Enter the license plate in CAD.",
    "10-29"=>"Enter a name in CAD to check roleplay warrants.",
    "10-41"=>"Beginning tour of duty. Your shift is active.",
    "10-55"=>"Intoxicated subject. Advise if EMS is needed.",
    "10-71"=>"Supervisor requested at scene. "+location,
    _=>DispatchCodes.Label(code)+"."
   });
   if(code=="10-9"&&repeat!=null)answer=repeat;
  }
  Log(m.Name,dept,call,"Radio code",sign+" / "+code);
  string replyCall=B.Calls.Any(c=>c.Id==call&&Wire.See(m,c))?call:"";
  Log("Dispatch",s.CommandChannel,replyCall,"Dispatch reply",answer);
  B.Log.Last().Signal100=code=="10-99";
  B.Log.Last().Sender=m.Name;B.Log.Last().MessageId=Guid.NewGuid().ToString("N");
  AutoDispatch();Save();
  return new Reply{Info=answer,Elapsed=elapsed,ShiftEnded=done,View=Wire.Copy(Snapshot(m))};
 }
}
public class RadioShift {
 public string Id,Sign,Department,Unit,State;
 public long Start; public bool Self;
}
}
