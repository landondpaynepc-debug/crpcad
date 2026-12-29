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
 bool AutoDispatch(){
  if(!practice&&feed!="ONLINE")return false;
  bool changed=false;
  var calls=B.Calls.Where(c=>c.Closed==0).OrderBy(c=>c.Priority).ThenBy(c=>c.Time).ThenBy(c=>c.Id);
  foreach(var c in calls){
   if(B.Units.Any(u=>u.Call==c.Id))continue;
   var unit=B.Units.Where(u=>u.State=="Available"&&string.IsNullOrEmpty(u.Call)&&u.Located&&c.Shared(u.Department))
    .Where(u=>UnitIdentity(u)!=c.RequesterId&&UnitIdentity(u)!=c.LastCleared)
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

