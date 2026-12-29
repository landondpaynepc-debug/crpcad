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
using var engine=new Engine(root,key,false);
var hashing=new SemaphoreSlim(4);
app.MapGet("/",()=>Results.Text("Carolina Roleplay | AetherDispatch Pro 17.2 | Open the Windows tablet to sign in."));
app.MapGet("/health",()=>Results.Json(new{online=true,community="Carolina Roleplay",storage=SnapshotStore.Persistent?"postgres":"temporary"}));
app.MapPost("/cad",async (HttpContext ctx)=>{
 var req=ctx.Request;
 ctx.Response.Headers["Cache-Control"]="no-store";
 if(!req.HasJsonContentType()||req.ContentLength is null or <1 or >262144)return Results.BadRequest();
 using var input=new MemoryStream();
 await req.Body.CopyToAsync(input);
 Request r;
 try{r=Wire.Read<Request>(input.ToArray());}catch{return Results.BadRequest();}
 if(r==null||input.Length>16384&&r.Op!="voice"&&r.Op!="clipPart")return Results.BadRequest();
 bool auth=r.Op=="login"||r.Op=="setup"||r.Op=="register";
 if(auth&&!hashing.Wait(0))return Results.StatusCode(429);
 try{
  var ip=ctx.Connection.RemoteIpAddress?.ToString()??"unknown";
  var forwarded=req.Headers["X-Forwarded-For"].ToString().Split(',').Last().Trim();
  if(System.Net.IPAddress.TryParse(forwarded,out var remote))ip=remote.ToString();
  return Results.Bytes(Wire.Write(engine.Execute(r,ip)),"application/json");
 }finally{if(auth)hashing.Release();}
});
app.Run("http://0.0.0.0:"+(Environment.GetEnvironmentVariable("PORT")??"10000"));
