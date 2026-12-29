using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Aether {
public class Clip {
 public string Id,Owner,Sign,Dept,Title;public long Time;public int Size,Seconds;public bool Sound;
 public const int Slice=120000,Max=32000000;
}
public partial class Engine {
 class PendingClip {public Clip Item; public Session User;public int Written;}
 Dictionary<string,PendingClip> staging=new Dictionary<string,PendingClip>();
 bool Review(Member m,Clip c){return !Wire.Civil(m)&&(m.Name==c.Owner||Wire.Admin(m)||m.Role=="Supervisor"&&m.Department==c.Dept);}
 long checkpoint;
 void RestoreShifts(){
  db.Shifts??=new List<ShiftEntry>();
  foreach(var entry in db.Shifts.Where(i=>i.End==0)){entry.End=entry.Seen;Log(entry.User,entry.Department,"","Clock out","Host restart / "+entry.Callsign);}
  checkpoint=Wire.Now;
 }
 ShiftEntry ActiveShift(Session session)=>session.ShiftStart==0?null:db.Shifts.LastOrDefault(i=>i.End==0&&i.User==session.Name&&i.Start==session.ShiftStart);
 long FinishShift(Session session,string reason,bool stale=false){
  var shift=ActiveShift(session);session.Sign=session.Dept="";session.ShiftStart=0;
  if(shift==null)return 0;
  shift.End=stale?shift.Seen:Math.Max(Wire.Now,shift.Start);
  Log(shift.User,shift.Department,"","Clock out",shift.Callsign+" / "+reason+" / "+(shift.End-shift.Start)+" s");
  return shift.End-shift.Start;
 }
 void Heartbeat(Session session){
  var now=Wire.Now;bool changed=false;
  foreach(var pair in Sessions.Where(x=>x.Value.ShiftStart>0).ToArray()){
   var entry=ActiveShift(pair.Value);
   if(entry==null||entry.Seen+120<now||pair.Value.Until<now){
    FinishShift(pair.Value,"Connection ended",true);Sessions.Remove(pair.Key);changed=true;
   }else if(pair.Value==session)entry.Seen=now;
  }
  if(changed||session.ShiftStart!=0&&now-checkpoint>=60){Save();checkpoint=now;}
 }
 Reply Ranking(Member m,Request r){
  Check(!Wire.Civil(m),"Staff leaderboard only.");Limit("leader:"+m.Name,25);
  long now=Wire.Now,cutoff=r.Value=="week"?now-604800:0;
  var records=db.Shifts.Where(x=>x.Start<=now&&(x.End==0||x.End>=cutoff)&&(r.Agency==""||r.Agency==null||x.Department==r.Agency));
  var totals=records.GroupBy(i=>i.User).Select(g=>new ShiftTotal{Name=g.Key,Shifts=g.Count(),Active=g.Any(i=>i.End==0),Seconds=g.Sum(i=>Math.Max(0,(i.End==0?now:i.End)-Math.Max(i.Start,cutoff)))}).OrderByDescending(t=>t.Seconds).ThenBy(t=>t.Name).ToArray();
  return new Reply{Ranking=totals};
 }
 Reply Evidence(Member m,Session s,Request r){
  Check(!Wire.Civil(m),"Staff sign-in required.");
  if(r.Op=="leaderboard")return Ranking(m,r);
  if(r.Op=="clockOut"){
   Check(s.ShiftStart>0,"No active shift.");long elapsed=FinishShift(s,"Member clocked out");Save();return new Reply{Elapsed=elapsed};
  }
  if(r.Op=="duty"){
   Check(!Sessions.Values.Any(other=>other.Name==m.Name&&other.ShiftStart>0),"Already clocked in. Sign out of the other session or wait two minutes after disconnecting.");
   Limit("shift:"+m.Name,20);
   var id=Required(r.Unit,12).ToUpperInvariant();
   Check(Regex.IsMatch(id,@"^[A-Z0-9][A-Z0-9\- ]{0,11}$"),"Enter a callsign using letters, numbers, spaces or hyphens.");
   Check(Wire.Dept(m,Choose(r.Agency,Wire.Agencies)),"Department access required.");
   Check(!Sessions.Values.Any(other=>other.Name!=m.Name&&other.Until>Wire.Now&&other.Sign==id),"Callsign already in use.");
   s.Sign=id;s.Dept=r.Agency;s.ShiftStart=Wire.Now;
   db.Shifts.Add(new ShiftEntry{User=m.Name,Department=s.Dept,Callsign=id,Start=s.ShiftStart,Seen=s.ShiftStart});
   Log(m.Name,s.Dept,"","Shift sign-on",id);Save();return new Reply{Info=id,ShiftStart=s.ShiftStart};
  }
  if(B.Clips==null)B.Clips=new List<Clip>();
  var folder=Path.Combine(Path.GetDirectoryName(path),"Bodycam");
  Directory.CreateDirectory(folder);
  Func<string,string> file=id=>Path.Combine(folder,id+".cam");
  if(r.Op=="clipRead"){
   var c=B.Clips.FirstOrDefault(t=>t.Id==r.Id&&Review(m,t));
   Check(c!=null&&r.Rev>=0&&r.Rev<c.Size&&r.Rev%Clip.Slice==0,"Recording unavailable.");
   if(r.Rev==0){Limit("review:"+m.Name,25);Log(m.Name,"ADMIN","","Recording opened",c.Id);Save();}
   using(var input=File.OpenRead(file(c.Id))){
    Check(input.Length==c.Size,"Recording damaged.");input.Position=r.Rev;
    return new Reply{Info=Convert.ToBase64String(new BinaryReader(input).ReadBytes(Math.Min(Clip.Slice,c.Size-r.Rev)))};
   }
  }
  Check(s.Sign!=""&&Wire.Dept(m,s.Dept),"Complete shift sign-on first.");
  if(r.Op=="clipStart"){
   Limit("capture:"+m.Name,8);
   foreach(var stale in staging.Where(p=>p.Value.Item.Time<Wire.Now-900).ToList()){
    File.Delete(file(stale.Key)+".part");staging.Remove(stale.Key);
   }
   Check(staging.Count<40&&!staging.Values.Any(p=>p.User==s),"Upload already in progress. Retry later.");
   Check(r.Rev>=12&&r.Rev<=Clip.Max&&r.Priority>0&&r.Priority<=65,"Clip outside size or time limits.");
   Check(new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace>150000000L+(staging.Count+1)*Clip.Max&&B.Clips.Where(x=>x.Owner==m.Name).Sum(x=>(long)x.Size)+r.Rev<2000000000L,"Bodycam storage full.");
   var c=new Clip{Id=Guid.NewGuid().ToString("N"),Owner=m.Name,Sign=s.Sign,Dept=s.Dept,Time=Wire.Now,Size=r.Rev,Title=Required(r.Text,90),Seconds=r.Priority,Sound=r.Value=="sound"};
   staging[c.Id]=new PendingClip{Item=c,User=s};return new Reply{Info=c.Id};
  }
  PendingClip p;
  Check(staging.TryGetValue(r.Id??"",out p)&&s==p.User,"Upload expired.");
  var item=p.Item;string tmp=file(item.Id)+".part";
  if(r.Op=="clipAbort"){File.Delete(tmp);staging.Remove(item.Id);return new Reply();}
  if(r.Op=="clipPart"){
   Check(p.Written==r.Rev&&r.Value!=null&&r.Value.Length<=160000,"Unexpected recording block.");
   var bytes=Convert.FromBase64String(r.Value);
   Check(bytes.Length==Math.Min(Clip.Slice,item.Size-r.Rev)&&bytes.Length>0,"Incorrect recording length.");
   using(var f=new FileStream(tmp,FileMode.Append,FileAccess.Write,FileShare.None))f.Write(bytes,0,bytes.Length);
   p.Written+=bytes.Length;return new Reply();
  }
  Check(r.Op=="clipFinish"&&p.Written==item.Size,"Incomplete recording.");
  using(var input=File.OpenRead(tmp))Film.Validate(input);
  File.Move(tmp,file(item.Id));
#if CLOUD
  SnapshotStore.Store(file(item.Id));
#endif
  staging.Remove(item.Id);B.Clips.Add(item);
  Log(m.Name,"ADMIN","","Recording saved",item.Dept+" / "+item.Sign+" / "+item.Id);Save();
  return new Reply{View=Wire.Copy(Snapshot(m)),Info="Recording saved."};
 }
}
}


