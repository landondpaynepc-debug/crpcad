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
Console.WriteLine("Aether 17.2.3 database ready = "+SnapshotStore.Persistent);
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
app.MapGet("/updates",()=>Results.Json(new {Version="17.2.3",Sha256=Environment.GetEnvironmentVariable("AETHER_RELEASE_SHA256")??""}));
app.MapGet("/",()=>Results.Text("AetherDispatch Pro 17.2.3 | Open the Windows tablet to sign in."));
app.MapGet("/health",()=>Results.Json(new{online=true,version="17.2.3",storage=SnapshotStore.Persistent?"postgres":"temporary"}));
app.MapPost("/cad",async (HttpContext ctx)=>{
 var req=ctx.Request;
 ctx.Response.Headers["Cache-Control"]="no-store";
 if(!req.HasJsonContentType()||req.ContentLength is null or <1 or >1050000)return Results.BadRequest();
 using var input=new MemoryStream();
 await req.Body.CopyToAsync(input);
 Request r;
 try{r=Wire.Read<Request>(input.ToArray());}catch{return Results.BadRequest();}
 if(r==null||input.Length>262144&&r.Op!="clipPart"||input.Length>16384&&r.Op!="voice"&&r.Op!="clipPart"&&r.Op!="logo")return Results.BadRequest();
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







