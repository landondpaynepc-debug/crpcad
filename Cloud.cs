using Aether;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
var builder=WebApplication.CreateBuilder(args);
var app=builder.Build();
var root=Environment.GetEnvironmentVariable("AETHER_DATA")??"/data";
var key=Environment.GetEnvironmentVariable("AETHER_SETUP_KEY");
if(key==null||key.Length<32)throw new Exception("Owner setup token is required.");
Directory.CreateDirectory(root);
SnapshotStore.Restore(root);
Console.WriteLine("Aether 17.4.0.0 database ready = "+SnapshotStore.Persistent);
using var engine=new Hub(root,key);
var probe=new GameFeed();
probe.Read(out _,out _,out _);
_ = Task.Run(async ()=>{
 try{using var http=new System.Net.Http.HttpClient();
 using var response=await http.GetAsync("https://api.erlc.gg/maps/fall_postals.png",System.Net.Http.HttpCompletionOption.ResponseHeadersRead);
 Console.WriteLine("ERLC postal map: "+(int)response.StatusCode+" / "+response.Content.Headers.ContentType);}
 catch{Console.WriteLine("ERLC postal map unavailable");}
});
var hashing=new SemaphoreSlim(4);
const string updateVersion="17.4.0.0",expected="C3C6DABF411D9F00A8D888B6F1846DBEAD994FFF9F50B36F65D60697290D0B69";
string published="";
_ = Task.Run(async ()=>{
 using var client=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromMinutes(3)};
 client.DefaultRequestHeaders.UserAgent.ParseAdd("AetherDispatch-ReleaseCheck/17.4.0.0");
 while(true){
  try{
   using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(3));
   using var release=await client.GetAsync("https://github.com/landondpaynepc-debug/crpcad/releases/download/v"+updateVersion+"/AetherDispatchPro.exe",System.Net.Http.HttpCompletionOption.ResponseHeadersRead,stop.Token);
   if(release.IsSuccessStatusCode&&release.Content.Headers.ContentLength==77981184){
    using var stream=await release.Content.ReadAsStreamAsync(stop.Token);
    var hash=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream,stop.Token));
    if(hash==expected){Volatile.Write(ref published,hash);Console.WriteLine("Settings release verified "+updateVersion);break;}
    Console.WriteLine("Settings release hash mismatch");break;
   }
   Console.WriteLine("Settings release pending "+(int)release.StatusCode);
  }catch{Console.WriteLine("Settings release check unavailable");}
  await Task.Delay(TimeSpan.FromMinutes(2));
 }
});
app.MapGet("/updates",(HttpContext ctx)=>{
 ctx.Response.Headers["Cache-Control"]="no-store";
 var hash=Volatile.Read(ref published);
 return Results.Json(new {Version=hash==""?"17.3.0.0":updateVersion,Sha256=hash==""?"71EB25A36E8E6C818DF49DF7162B361E0B89D7DABC618034D41578814CC7ED97":hash},new System.Text.Json.JsonSerializerOptions{PropertyNamingPolicy=null});
});
app.MapGet("/",()=>Results.Text("AetherDispatch Pro 17.4.0.0 | Open the Windows tablet to sign in."));
app.MapGet("/health",()=>Results.Json(new{online=true,version="17.4.0.0",storage=SnapshotStore.Persistent?"postgres":"temporary"}));
app.MapPost("/cad",async (HttpContext ctx)=>{
 var req=ctx.Request;
 ctx.Response.Headers["Cache-Control"]="no-store";
 if(!req.HasJsonContentType()||req.ContentLength is null or <1 or >1050000)return Results.BadRequest();
 using var input=new MemoryStream();
 await req.Body.CopyToAsync(input);
 Request r;
 try{r=Wire.Read<Request>(input.ToArray());}catch{return Results.BadRequest();}
 if(r==null||input.Length>262144&&r.Op!="clipPart"||input.Length>16384&&r.Op!="voice"&&r.Op!="clipPart"&&r.Op!="logo"&&!(r.Kind=="Character"&&(r.Op=="record"||r.Op=="civilEdit")&&input.Length<190000))return Results.BadRequest();
 bool auth=r.Op=="signUp"||r.Op=="signIn";
 if(auth&&!hashing.Wait(0))return Results.StatusCode(429);
 try{
  var ip=ctx.Connection.RemoteIpAddress?.ToString()??"unknown";
  var forwarded=req.Headers["X-Forwarded-For"].ToString().Split(',').Last().Trim();
  if(System.Net.IPAddress.TryParse(forwarded,out var remote))ip=remote.ToString();
  return Results.Bytes(Wire.Write(engine.Handle(r,ip)),"application/json");
 }finally{if(auth)hashing.Release();}
});
app.Run("http://0.0.0.0:"+(Environment.GetEnvironmentVariable("PORT")??"10000"));
