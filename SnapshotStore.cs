using System;
using System.IO;
using Npgsql;
namespace Aether {
static class SnapshotStore {
 static string connection,baseDir;
 static readonly System.Collections.Concurrent.ConcurrentDictionary<string,long> revs=new();
 public static bool Persistent=>connection!=null;
 public static void Restore(string root){
  baseDir=root;
  var uri=Environment.GetEnvironmentVariable("DATABASE_URL");
  if(string.IsNullOrWhiteSpace(uri)){Console.WriteLine("CAD storage: temporary");return;}
  var normalized=uri.Trim().Trim('"','\'','\uFEFF');
  var match=System.Text.RegularExpressions.Regex.Match(normalized,@"(?i)postgres(?:ql)?://[^\s""'<>]+");
  if(match.Success)normalized=match.Value;
  else if(normalized.StartsWith("Host=",StringComparison.OrdinalIgnoreCase)){
   var config=new NpgsqlConnectionStringBuilder(normalized);
   normalized=new UriBuilder("postgresql",config.Host,config.Port,config.Database){UserName=Uri.EscapeDataString(config.Username),Password=Uri.EscapeDataString(config.Password)}.Uri.AbsoluteUri;
  }
  else if(normalized.Contains('@')&&normalized.Contains(':')&&!normalized.Contains("://"))normalized="postgresql://"+normalized;
  if(!Uri.TryCreate(normalized,UriKind.Absolute,out var u)||!(u.Scheme=="postgres"||u.Scheme=="postgresql")||!u.UserInfo.Contains(':')||u.Host.Length<2||u.AbsolutePath.Length<2)
   throw new InvalidOperationException("A complete PostgreSQL connection URL is required. " + (normalized.Contains('@')?"Check URI formatting.":"Missing embedded login. Copy Internal Database URL, not the hostname."));
  var parts=u.UserInfo.Split(':',2);
  connection=new NpgsqlConnectionStringBuilder{Host=u.Host,Port=u.Port<0?5432:u.Port,Database=u.AbsolutePath.Trim('/'),Username=Uri.UnescapeDataString(parts[0]),Password=Uri.UnescapeDataString(parts[1]),SslMode=SslMode.Require,MaxPoolSize=5,Timeout=10}.ConnectionString;
  using var db=new NpgsqlConnection(connection);db.Open();
  using(var q=new NpgsqlCommand("CREATE TABLE IF NOT EXISTS aether_files(path text PRIMARY KEY, rev bigint NOT NULL, content bytea NOT NULL)",db))q.ExecuteNonQuery();
  using var query=new NpgsqlCommand("SELECT path,rev,content FROM aether_files",db);
  using var reader=query.ExecuteReader();
  while(reader.Read()){
   var name=reader.GetString(0);
   if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"^(directory\.json|[a-f0-9]{32}/(cad\.json|feed\.bin|Bodycam/[a-f0-9]{32}\.cam))$"))throw new IOException("Bad file name.");
   var path=Path.Combine(root,name);Directory.CreateDirectory(Path.GetDirectoryName(path));
   revs[name]=reader.GetInt64(1);File.WriteAllBytes(path,reader.GetFieldValue<byte[]>(2));
  }
  Console.WriteLine("CAD storage: postgres connected");
 }
 public static void Store(string file){
  if(!Persistent)return;
  string name=Path.GetRelativePath(baseDir,file);
  if(name.EndsWith(".new")||name.EndsWith(".tmp"))name=name[..^4];
  long rev=revs.GetOrAdd(name,0);
  using var db=new NpgsqlConnection(connection);db.Open();
  using var q=new NpgsqlCommand(rev==0?"INSERT INTO aether_files VALUES(@path,1,@data) ON CONFLICT DO NOTHING":"UPDATE aether_files SET rev=rev+1,content=@data WHERE path=@path AND rev=@rev",db);
  q.Parameters.AddWithValue("path",name);q.Parameters.AddWithValue("data",File.ReadAllBytes(file));if(rev!=0)q.Parameters.AddWithValue("rev",rev);
  if(q.ExecuteNonQuery()!=1)throw new IOException("Concurrent update. Reload server.");
  revs[name]=rev+1;
 }
}
static class Film {
 public static void Validate(Stream stream){
  var reader=new BinaryReader(stream);
  if(reader.ReadInt32()!=0x314D4341)throw new Reject("Bad recording.");
  int duration=reader.ReadInt32(),audio=reader.ReadInt32(),last=-1,count=0;
  if(duration<1||duration>65000||audio!=0&&audio!=16*duration)throw new Reject("Invalid audio.");
  stream.Position+=audio;
  while(stream.Position<stream.Length){
   int at=reader.ReadInt32(),n=reader.ReadInt32();
   if(at<=last||at>duration||n<16||n>1500000||++count>320||stream.Position+n>stream.Length||reader.ReadByte()!=255||reader.ReadByte()!=216)throw new Reject("Invalid frame.");
   stream.Position+=n-4;if(reader.ReadByte()!=255||reader.ReadByte()!=217)throw new Reject("Bad JPEG.");last=at;
  }
  if(count==0)throw new Reject("Empty recording.");
 }
}
}


