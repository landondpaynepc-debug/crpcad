using System;
using System.IO;
using Npgsql;
namespace Aether {
static class SnapshotStore {
 static string connection;static long revision;
 public static bool Persistent=>connection!=null;
 public static void Restore(string root){
  var uri=Environment.GetEnvironmentVariable("DATABASE_URL");
  if(string.IsNullOrWhiteSpace(uri))return;
  var u=new Uri(uri);var parts=u.UserInfo.Split(':',2);
  connection=new NpgsqlConnectionStringBuilder{Host=u.Host,Port=u.Port<0?5432:u.Port,Database=u.AbsolutePath.Trim('/'),Username=Uri.UnescapeDataString(parts[0]),Password=Uri.UnescapeDataString(parts[1]),SslMode=SslMode.Require,MaxPoolSize=3,Timeout=10}.ConnectionString;
  using var db=new NpgsqlConnection(connection);db.Open();
  using(var q=new NpgsqlCommand("CREATE TABLE IF NOT EXISTS crp_board(id int PRIMARY KEY, rev bigint NOT NULL, content bytea NOT NULL)",db))q.ExecuteNonQuery();
  using var query=new NpgsqlCommand("SELECT rev,content FROM crp_board WHERE id=1",db);
  using var reader=query.ExecuteReader();
  if(reader.Read()){
   revision=reader.GetInt64(0);
   var data=Wire.Read<Database>(reader.GetFieldValue<byte[]>(1));
   data.Data.Clips?.RemoveAll(c=>!File.Exists(Path.Combine(root,"Bodycam",c.Id+".cam")));
   File.WriteAllBytes(Path.Combine(root,"cad.json"),Wire.Write(data));
  }
 }
 public static void Store(string file){
  if(!Persistent)return;
  using var db=new NpgsqlConnection(connection);db.Open();
  using var q=new NpgsqlCommand(revision==0?"INSERT INTO crp_board VALUES(1,1,@data) ON CONFLICT DO NOTHING":"UPDATE crp_board SET rev=rev+1,content=@data WHERE id=1 AND rev=@rev",db);
  q.Parameters.AddWithValue("data",File.ReadAllBytes(file));if(revision!=0)q.Parameters.AddWithValue("rev",revision);
  if(q.ExecuteNonQuery()!=1)throw new IOException("Another server has the active board.");
  revision++;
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
