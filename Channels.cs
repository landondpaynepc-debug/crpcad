using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Linq;
namespace Aether {
public partial class Engine {
 class Burst {public long Until;public string Data,Agency,Call;}
 readonly Dictionary<string,Burst> audio=new Dictionary<string,Burst>();
 void PurgeAudio(){
  foreach(var k in audio.Where(item=>item.Value.Until<=Wire.Now).Select(item=>item.Key).ToList())audio.Remove(k);
 }
 Reply Receive(Member m,Request r){
  Check(!Wire.Civil(m),"Staff only.");
  Burst burst;
  Check(audio.TryGetValue(r.Key??"",out burst),"Voice expired.");
  Check(burst.Call==""?Wire.CanHear(m,burst.Agency):B.Calls.Any(c=>c.Id==burst.Call&&Wire.See(m,c)),"Channel restricted.");
  return new Reply{Info=burst.Data};
 }
 string Transmit(Member m,Request r){
  bool voice=r.Op=="voice";var dept=Choose(r.Agency,Wire.Air);
  string id=r.Id??"";
  if(id=="")Check(Wire.CanHear(m,dept),"Channel restricted.");
  else{
   var call=B.Calls.FirstOrDefault(c=>c.Id==id&&Wire.See(m,c)&&c.Agency==dept&&c.Closed==0);
   Check(call!=null&&call.Patched,"Joint channel unavailable.");
  }
  string txt=voice?"Voice transmission":Required(r.Text,400);
  string key=null;
  if(voice){
   Limit("voice:"+m.Name,24);Check(r.Value!=null&&r.Value.Length<=175000,"Maximum transmission is 8 seconds.");
   byte[] raw;
   try{raw=Convert.FromBase64String(r.Value);}catch(FormatException){throw new Reject("Invalid audio.");}
   Check(raw.Length>=1600&&raw.Length<=128000&&raw.Length%2==0,"Hold PTT longer or release within 8 seconds.");
   Check(audio.Count<256,"Voice buffer busy.");
   key=Guid.NewGuid().ToString("N");txt+=" • "+(raw.Length/16000.0).ToString("0.0")+" s";
   audio[key]=new Burst{Agency=dept,Call=id,Until=Wire.Now+30,Data=r.Value};
  }
  Log(m.Name,dept,id,voice?"PTT":"Radio",(String.IsNullOrEmpty(Sessions[r.Token].Sign)?(String.IsNullOrEmpty(m.Unit)?"":m.Unit+"  /  "):Sessions[r.Token].Sign+"  /  ")+txt);
  B.Log.Last().AudioId=key;
  var session=Sessions[r.Token];
  if(session.ShiftStart>0){
   session.CommandTicket=Wire.RandomKey();session.CommandUntil=Wire.Now+15;session.CommandChannel=dept;
  }
  return "";
 }
 readonly Dictionary<string,Tuple<string,long>> pending=new Dictionary<string,Tuple<string,long>>();
 const string Alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
 static string NewSeed(){
  var b=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);
  return new String(b.Select(i=>Alphabet[i&31]).ToArray());
 }
 internal static string Pin(string secret,long tick){
  var bytes=new List<byte>();int buffer=0,bits=0;
  foreach(char ch in secret){buffer=(buffer<<5)|Alphabet.IndexOf(ch);bits+=5;if(bits>=8){bits-=8;bytes.Add((byte)(buffer>>bits));}}
  var counter=BitConverter.GetBytes(tick);if(BitConverter.IsLittleEndian)Array.Reverse(counter);
  using(var mac=new HMACSHA1(bytes.ToArray())){
   var result=mac.ComputeHash(counter);int pos=result[19]&15;
   int num=(result[pos]&127)<<24|result[pos+1]<<16|result[pos+2]<<8|result[pos+3];
   return (num%1000000).ToString("D6",System.Globalization.CultureInfo.InvariantCulture);
  }
 }
 static long Verify(string seed,string code,long last){
  for(int j=-1;j<=1;j++){long step=Wire.Now/30+j;if(step>last&&Same(Pin(seed,step),code))return step;}
  throw new Reject("Enter a fresh six-digit authenticator PIN. Check your clock.");
 }
 static void VerifyPin(Credential user,string code){user.LastCode=Verify(user.Seed,code,user.LastCode);}
 Reply Security(Member m,Request r){
  var cred=db.Users.First(u=>u.User==m);Check(cred.Hash!=null,"Practice accounts cannot enroll.");
  Limit("factor:"+m.Name,8);
  if(r.Op=="unenroll"){
   Check(!String.IsNullOrEmpty(cred.Seed),"No authenticator enabled.");VerifyPin(cred,r.Code);cred.Seed=null;cred.LastCode=0;
  }else{
   Check(String.IsNullOrEmpty(cred.Seed),"Authenticator already enabled.");
   if(r.Op=="enroll"){
    string seed=NewSeed();pending[r.Token]=Tuple.Create(seed,Wire.Now+300);return new Reply{Info=seed};
   }
   Tuple<string,long> item;
   Check(pending.TryGetValue(r.Token,out item)&&item.Item2>=Wire.Now,"Enrollment expired. Start again.");
   cred.LastCode=Verify(item.Item1,r.Code,0);cred.Seed=item.Item1;pending.Remove(r.Token);
  }
  foreach(var k in Sessions.Where(x=>x.Value.Name==m.Name&&x.Key!=r.Token).Select(x=>x.Key).ToList()){FinishShift(Sessions[k],"Security settings changed");Sessions.Remove(k);}
  Log(m.Name,"ADMIN","","Security",cred.Seed==null?"Authenticator disabled":"Authenticator activated");Save();
  return new Reply{View=Wire.Copy(Snapshot(m)),Info="Security settings updated."};
 }
}
}
