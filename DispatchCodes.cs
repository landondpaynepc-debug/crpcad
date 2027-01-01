using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Aether {
public static class DispatchCodes {
 // Shared by the local phrase recognizer, the guide, and the authoritative host.
 public static readonly Dictionary<string,string> Statuses=new(){
  ["10-8"]="Available",["10-6"]="Busy",["10-7"]="Off duty",["10-42"]="Off duty",
  ["10-76"]="En route",["10-97"]="On scene",["10-15"]="Transport"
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
  var match=Regex.Match(message.Trim().ToUpperInvariant(),
   @"^(?:DISPATCH[ ,]+)?(?:UNIT +)?([A-Z0-9][A-Z0-9 -]*?)[ ,]+(?:TO DISPATCH[ ,]+)?(?:SHOW ME |I AM |GOING )?(10[- ]\d{1,2}|(?:PC|PENAL CODE|P C)?[ -]*\d{3})[.!]?$");
  if(!match.Success||Wire.IndexKey(match.Groups[1].Value)!=Wire.IndexKey(sign))return null;
  string code=match.Groups[2].Value.Trim();
  if(code.StartsWith("10-")||code.StartsWith("10 ")){
   code=code.Replace(' ','-');return Statuses.ContainsKey(code)?code:null;
  }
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
   view.RadioRoster.Add(new RadioShift{Start=s.ShiftStart,Sign=s.Sign,Department=s.Dept,Unit=u?.Id??"",State=u?.State??s.PendingState,Self=s.Name==viewer.Name});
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
 Reply DispatchCommand(Member m,Session s,Request r){
  Check(!Wire.Civil(m)&&s.ShiftStart!=0&&Wire.Dept(m,s.Dept),"Clock in before reporting a code.");
  Check(r.Unit==s.Sign&&s.ShiftStart==r.ShiftStart&&s.Dept==r.Agency,"Your shift changed. Repeat your callsign and code.");
  Check(s.CommandTicket!=""&&s.CommandTicket==r.Key&&s.CommandUntil>=Wire.Now,"Transmission expired. Repeat your callsign and code.");
  s.CommandTicket="";
  var code=DispatchCodes.Parse(r.Text,s.Sign);
  Check(code!=null,"Dispatch needs your callsign and a supported code.");
  var u=ShiftUnit(m,s,true);
  var sign=s.Sign;var dept=s.Dept;
  string call=u?.Call??"",answer;
  long elapsed=0;
  Check((u?.GameId??"")==r.GameId&&(u?.Id??"")==r.Id&&(u?.Rev??0)==r.Rev,"Roster or assignment changed. Repeat your code.");
  bool done=DispatchCodes.EndsShift(code);
  if(DispatchCodes.Incidents.TryGetValue(code,out var kind)){
   answer=sign+", copy penal code "+code+", "+kind+". "+(call!=""?"Added to your assigned call.":"Advise location and whether you need backup.");
  }else{
   var state=DispatchCodes.Statuses[code];
   if(state=="On scene"||state=="Transport"||state=="En route")
    Check(call!=""&&B.Calls.Any(i=>i.Id==call&&i.Closed==0),"No active assignment. Confirm your call with dispatch.");
   if(done){
    elapsed=FinishShift(s,"Radio "+code);
    answer=sign+", copy "+code+". Off duty. Signing you off.";
   }else{
    if(u!=null)ChangeUnitStatus(u,state);else s.PendingState=state;
    answer=sign+", copy "+code+". "+state+"."+(u==null?" CAD shift only. No linked unit.":"");
   }
  }
  Log(m.Name,dept,call,"Radio code",sign+" / "+code);
  Log("Dispatch",s.CommandChannel,call,"Dispatch reply",answer);
  B.Log.Last().Sender=m.Name;B.Log.Last().MessageId=Guid.NewGuid().ToString("N");
  AutoDispatch();Save();
  return new Reply{Info=answer,Elapsed=elapsed,ShiftEnded=done,View=Wire.Copy(Snapshot(m))};
 }
}
public class RadioShift {
 public string Sign,Department,Unit,State;
 public long Start; public bool Self;
}
}
