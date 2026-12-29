using System;
using System.Linq;
using System.Collections.Generic;
namespace Aether {
public partial class Engine {
 static string UnitIdentity(Unit u){return string.IsNullOrEmpty(u.GameId)?u.Id:u.GameId;}
 static bool AccessCode(string department,string entered){
  var name=department=="PD"||department=="SO"?"LEO":department;
  var expected=Environment.GetEnvironmentVariable("CRP_"+name+"_CODE");
#if TEST
  expected=name=="LEO"?"POLICE-TEST":name=="FIRE"?"FIRE-TEST":"ROAD-TEST";
#endif
  if(string.IsNullOrEmpty(expected))expected=LocalCode(name);
  return !string.IsNullOrWhiteSpace(expected)&&Same(expected,(entered??"").Trim().ToUpperInvariant());
 }
 static string LocalCode(string name){
#if CLOUD
  return null;
#else
  return ConsoleWindow.HostCode(name);
#endif
 }
 string Panic(Member m,Session s){
  Check(!Wire.Civil(m)&&!string.IsNullOrEmpty(s.Sign)&&Wire.Dept(m,s.Dept),"Sign on to a department shift first.");
  var active=B.Calls.FirstOrDefault(i=>i.Emergency&&i.Owner==m.Name&&i.Closed==0);
  if(active!=null)return "Panic already active  /  "+active.Id;
  Limit("panic:"+m.Name,4);
  var u=B.Units.FirstOrDefault(i=>i.Department==s.Dept&&(practice?i.Id==s.Sign:!string.IsNullOrEmpty(m.PlayerKey)&&i.GameId==m.PlayerKey));
  bool fixedPoint=u!=null&&u.Located&&(practice||feed=="ONLINE")&&Wire.Zones.Contains(u.Zone);
  string addr=u!=null&&(practice||feed=="ONLINE")&&!string.IsNullOrWhiteSpace(u.Place)?u.Place:fixedPoint?u.Zone:"Location unavailable";
  var c=New(s.Dept,"PANIC  /  "+s.Sign,addr,"Emergency traffic. "+s.Sign+" requests immediate assistance. "+(fixedPoint?"Position source: "+u.Source:"No map fix. Confirm location by radio."),fixedPoint?(int)u.Px(Wire.Now):0,fixedPoint?(int)u.Py(Wire.Now):0,1,fixedPoint?u.Zone:Wire.Zones[0],m.Name);
  c.PanicSign=s.Sign;c.NoFix=!fixedPoint;
  if(!fixedPoint){c.X=c.Y=-1;c.Zone="Unconfirmed";}
  c.RequesterId=u==null?m.PlayerKey:UnitIdentity(u);
  if(s.Dept=="PD"||s.Dept=="SO")c.Partners.Add(s.Dept=="PD"?"SO":"PD");
  Log(m.Name,s.Dept,c.Id,"Panic activated",s.Sign+"  /  "+addr);
  return "Panic transmitted  /  "+c.Id;
 }
 bool AutoDispatch(){
  if(!practice&&feed!="ONLINE")return false;
  bool changed=false;
  var calls=B.Calls.Where(c=>c.Closed==0&&!c.NoFix).OrderByDescending(c=>c.Emergency).ThenBy(c=>c.Priority).ThenBy(c=>c.Time).ThenBy(c=>c.Id);
  foreach(var c in calls){
   if(B.Units.Any(u=>u.Call==c.Id))continue;
   var unit=B.Units.Where(u=>u.State=="Available"&&string.IsNullOrEmpty(u.Call)&&u.Located&&c.Shared(u.Department))
    .Where(u=>UnitIdentity(u)!=c.RequesterId&&(!c.Emergency||u.Id!=c.PanicSign)&&UnitIdentity(u)!=c.LastCleared)
    .Where(u=>{var policy=B.Rules.First(x=>x.Agency==u.Department);
      if(!practice&&u.Department=="FIRE"&&u.Type=="Fire / EMS")return true;
      return u.Crew>=policy.Crew&&policy.Types.Split(',').Any(t=>string.Equals(t.Trim(),u.Type,StringComparison.OrdinalIgnoreCase));})
    .OrderBy(u=>Wire.Distance(u,c)).ThenBy(u=>u.Id,StringComparer.Ordinal).FirstOrDefault();
   if(unit==null)continue;
   Assign(c,unit);
   Log("CRP Dispatch",unit.Department,c.Id,"Auto dispatch",unit.Id+"  /  P"+c.Priority+"  /  "+c.Kind+"  /  "+c.Address+"  /  "+(practice?"Training":unit.Source));
   changed=true;
  }
  return changed;
 }
}
}


