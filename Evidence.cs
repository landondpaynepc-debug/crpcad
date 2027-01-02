using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Aether {
public class Clip {
 public string UploadKey;public string Id,Owner,Sign,Dept,Title;public long Time;public int Size,Seconds;public bool Sound;
 public const int Slice=120000,FastSlice=720000,Max=32000000;
}
public partial class Engine {
 class PendingClip {public Clip Item; public Session User;public int Written,Block;}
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
  var shift=ActiveShift(session);
  if(shift!=null)MarkOffDuty(session);
  session.LinkedGameId=session.PendingState=session.CommandTicket="";
  session.Sign=session.Dept="";session.ShiftStart=0;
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
   Check(s.ShiftStart>0,"No active shift.");long elapsed=FinishShift(s,"Member clocked out");AutoDispatch();Save();return new Reply{Elapsed=elapsed};
  }
  if(r.Op=="duty"){
   Check(!Sessions.Values.Any(other=>other.Name==m.Name&&other.ShiftStart>0),"Already clocked in. Sign out of the other session or wait two minutes after disconnecting.");
   Limit("shift:"+m.Name,20);
   var id=Required(r.Unit,12).ToUpperInvariant();
   Check(Regex.IsMatch(id,@"^[A-Z0-9][A-Z0-9\- ]{0,11}$"),"Enter a callsign using letters, numbers, spaces or hyphens.");
   Check(Wire.Dept(m,Choose(r.Agency,Wire.Agencies)),"Department access required.");
   Check(!Sessions.Values.Any(other=>other.Name!=m.Name&&other.Until>Wire.Now&&Wire.IndexKey(other.Sign)==Wire.IndexKey(id)),"Callsign already in use.");
   SyncRoster();
   s.RosterId=Guid.NewGuid().ToString("N");s.Sign=id;s.Dept=r.Agency;s.ShiftStart=Wire.Now;
   var unit=ShiftUnit(m,s);
   if(unit==null)s.PendingState="Available";
   else if(unit.State=="Off duty")Status(unit,"Available");
   db.Shifts.Add(new ShiftEntry{User=m.Name,Department=s.Dept,Callsign=id,Start=s.ShiftStart,Seen=s.ShiftStart});
   Log(m.Name,s.Dept,"","Shift sign-on",id);AutoDispatch();Save();return new Reply{Info=id,ShiftStart=s.ShiftStart};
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
   bool resumable=!string.IsNullOrEmpty(r.Key);
   if(resumable){
    Check(Guid.TryParseExact(r.Key,"N",out _),"Invalid recording reference.");
    var saved=B.Clips.FirstOrDefault(c=>c.Owner==m.Name&&c.UploadKey==r.Key);
    if(saved!=null){
     Check(saved.Dept==s.Dept&&saved.Sign==s.Sign&&saved.Size==r.Rev,"Recording details changed.");
     return new Reply{View=Wire.Copy(Snapshot(m)),Info=saved.Id,UploadOffset=saved.Size};
    }
    var prior=staging.Values.FirstOrDefault(v=>v.Item.UploadKey==r.Key&&v.Item.Owner==m.Name);
    if(prior!=null){
     Check(prior.Item.Sign==s.Sign&&prior.Item.Dept==s.Dept&&prior.Item.Size==r.Rev,"Recording details changed.");
     prior.User=s;
     return new Reply{Info=prior.Item.Id,UploadOffset=prior.Written,BlockSize=prior.Block};
    }
   }
   foreach(var old in staging.Where(v=>v.Value.User==s).ToList()){File.Delete(file(old.Key)+".part");staging.Remove(old.Key);}
   Check(staging.Count<40,"Too many uploads. Try again shortly.");
   Check(r.Rev>=12&&r.Rev<=Clip.Max&&r.Priority>0&&r.Priority<=65,"Clip outside size or time limits.");
   Check(new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace>150000000L+(staging.Count+1)*Clip.Max&&B.Clips.Where(x=>x.Owner==m.Name).Sum(x=>(long)x.Size)+r.Rev<2000000000L,"Bodycam storage full.");
   var c=new Clip{UploadKey=r.Key,Id=Guid.NewGuid().ToString("N"),Owner=m.Name,Sign=s.Sign,Dept=s.Dept,Time=Wire.Now,Size=r.Rev,Title=Required(r.Text,90),Seconds=r.Priority,Sound=r.Value=="sound"};
   int block=resumable?Clip.FastSlice:Clip.Slice;
   staging[c.Id]=new PendingClip{Item=c,User=s,Block=block};return new Reply{Info=c.Id,BlockSize=block};
  }
  PendingClip p;
  Check(staging.TryGetValue(r.Id??"",out p)&&s==p.User,"Upload expired.");
  var item=p.Item;string tmp=file(item.Id)+".part";
  if(r.Op=="clipAbort"){File.Delete(tmp);staging.Remove(item.Id);return new Reply();}
  if(r.Op=="clipPart"){
   Check(p.Written==r.Rev&&r.Value!=null&&r.Value.Length<=p.Block*4/3,"Unexpected recording block.");
   var bytes=Convert.FromBase64String(r.Value.Replace('_','/'));
   Check(bytes.Length==Math.Min(p.Block,item.Size-r.Rev)&&bytes.Length>0,"Incorrect recording length.");
   using(var f=new FileStream(tmp,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None)){
    Check(f.Length>=p.Written,"Incomplete temporary file.");
    f.SetLength(p.Written);f.Position=p.Written;f.Write(bytes,0,bytes.Length);
   }
   p.Written+=bytes.Length;return new Reply();
  }
  Check(r.Op=="clipFinish"&&p.Written==item.Size,"Incomplete recording.");
  using(var input=File.OpenRead(tmp))Film.Validate(input);
  File.Move(tmp,file(item.Id));staging.Remove(item.Id);
#if CLOUD
  SnapshotStore.Store(file(item.Id));
#endif
  B.Clips.Add(item);
  try{Log(m.Name,"ADMIN","","Recording saved",item.Dept+" / "+item.Sign+" / "+item.Id);Save();}
  catch{B.Clips.Remove(item);throw;}
  return new Reply{View=Wire.Copy(Snapshot(m)),Info="Recording saved."};
 }
}
}
