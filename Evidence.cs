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
 Reply Evidence(Member m,Session s,Request r){
  Check(!Wire.Civil(m),"Staff sign-in required.");
  if(r.Op=="duty"){
   Limit("shift:"+m.Name,20);
   var id=Required(r.Unit,12).ToUpperInvariant();
   Check(Regex.IsMatch(id,@"^[A-Z0-9][A-Z0-9\- ]{0,11}$"),"Enter a callsign using letters, numbers, spaces or hyphens.");
   Check(Wire.Dept(m,Choose(r.Agency,Wire.Agencies)),"Department access required.");
   Check(!Sessions.Values.Any(other=>other.Name!=m.Name&&other.Until>Wire.Now&&other.Sign==id),"Callsign already in use.");
   s.Sign=id;s.Dept=r.Agency;Log(m.Name,s.Dept,"","Shift sign-on",id);Save();return new Reply{Info=id};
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

