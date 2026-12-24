using System.Diagnostics;
using Hangfire;
using Hangfire.Storage;
using Microsoft.EntityFrameworkCore;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;
using Nexo.Api.Identity;
using Nexo.Application.Common;

namespace Nexo.Api.Modules;

public record PartialCheck(string Label, string State, string Value);
public static class HealthRules
{
    public static bool TestMail(bool production,string host) => production &&
        Nexo.Application.Platform.MailRules.TestServer(host);
    public static string Disk(double gb) => gb < 3 ? "Caído" : gb < 10 ? "Aviso" : "Operativo";
    public static string Database(bool pending,int invalid) => pending || invalid>0 ? "Aviso":"Operativo";
    public static string Evolution(bool configured) => configured?"Operativo":"Aviso";
}
public record Probe(string Id, string Name, bool External, string State, long Ms, List<PartialCheck> Checks);

internal sealed class HealthMonitor(IConfiguration config, IHostEnvironment env, NexoDbContext db,
    IHttpClientFactory clients, Evolution evolution, IServiceProvider provider)
{
    /// <summary>Servicios que se vigilan, con el nombre que ve el superadministrador.</summary>
    public static readonly IReadOnlyDictionary<string,string> Names=new Dictionary<string,string>{
        ["api"]="API de Nexo",["db"]="PostgreSQL",["smtp"]="Correo (SMTP)",["evolution"]="WhatsApp · Evolution",["jobs"]="Hangfire",
        ["signal"]="Tiempo real · SignalR",["push"]="Web Push",["files"]="Almacenamiento",["maps"]="Mapas · OpenFreeMap",
    };

    public async Task<Probe[]> Read(CancellationToken token)
    {
        async Task<Probe> Run(string id,bool external,Func<Action<string,string,string>,CancellationToken,Task> test)
        {
            var watch=Stopwatch.StartNew();
            var checks=new List<PartialCheck>();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            try { await test((label,value,state)=>checks.Add(new(label,state,value)),timeout.Token); }
            catch(Exception) when(!token.IsCancellationRequested)
            { checks.Add(new("Verificación","Caído",timeout.IsCancellationRequested?"Tiempo agotado":id=="evolution"?"Sin conexión":"No se pudo completar")); }
            return new(id,Names[id],external,checks.Any(x=>x.State=="Caído")?"Caído":checks.Any(x=>x.State=="Aviso")?"Aviso":"Operativo",
                (long)Math.Ceiling(watch.Elapsed.TotalMilliseconds),checks);
        }
        const string ok="Operativo";
        return await Task.WhenAll(
            Run("api",false,async (add,ct)=>{
                using var res=await clients.CreateClient().GetAsync("http://localhost:8080/health/live",ct);
                add("Respuesta HTTP",((int)res.StatusCode).ToString(),res.IsSuccessStatusCode?ok:"Caído");
                add("Entorno",env.EnvironmentName,ok);
                add("Contenedor de API",Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER")=="true"?"En ejecución":"Fuera de Docker",ok);
                add("Memoria",Process.GetCurrentProcess().WorkingSet64/1048576+" MB",ok);
            }),
            Run("db",false,async (add,ct)=>{
                await db.Database.ExecuteSqlRawAsync("SELECT 1",ct);
                add("Consulta de prueba","SELECT 1",ok);
                await using var connection=new Npgsql.NpgsqlConnection(config.GetConnectionString("Nexo"));
                await connection.OpenAsync(ct);
                await using var query=new Npgsql.NpgsqlCommand("""
                    select pg_database_size(current_database()),
                      (select count(*) from pg_stat_activity where backend_type='client backend'),
                      current_setting('max_connections'),
                      (select count(*) from service_order_attachments)+(select count(*) from visit_attachments)
                      +(select count(*) from support_attachments);
                    select * from "__EFMigrationsHistory";
                    """,connection);
                await using var reader=await query.ExecuteReaderAsync(ct);
                await reader.ReadAsync(ct);
                add("Tamaño de la base",$"{reader.GetInt64(0)/1048576d:N1} MB",ok);
                add("Conexiones",$"{reader.GetInt64(1)} de {reader.GetString(2)}",ok);
                add("Archivos subidos",reader.GetInt64(3).ToString(),ok);
                await reader.NextResultAsync(ct);
                var migrations=new HashSet<string>();
                while(await reader.ReadAsync(ct))migrations.Add(reader.GetString(0));
                var applied=migrations.Count;
                var invalid=await db.Database.SqlQueryRaw<int>("select count(*)::int as \"Value\" from pg_index where not indisvalid").SingleAsync(ct);
                add("Índices inválidos",invalid.ToString(),HealthRules.Database(false,invalid));
                var total=db.Database.GetMigrations().Count();
                add("Migraciones",$"{applied} de {total}",HealthRules.Database(db.Database.GetMigrations().Except(migrations).Any(),0));
            }),
            Run("smtp",true,async (add,ct)=>{
                var mail=provider.GetRequiredService<MailServer>().Current;
                if(mail.Mode!=EmailMode.Smtp||string.IsNullOrWhiteSpace(mail.Host)){add("Correo","SMTP sin configurar","Aviso");return;}
                if(HealthRules.TestMail(env.IsProduction(),mail.Host))add("Configuración","Servidor de pruebas en Producción","Aviso");
                using var smtp=new MailKit.Net.Smtp.SmtpClient();
                await smtp.ConnectAsync(mail.Host,mail.Port,MailKit.Security.SecureSocketOptions.Auto,ct);
                add("Conexión SMTP","Puerto "+mail.Port,ok);
                add("Cifrado",smtp.IsSecure?"TLS":"Sin TLS",ok);
                await smtp.NoOpAsync(ct);
                add("Servidor","Acepta comandos",ok);
                await smtp.DisconnectAsync(true,ct);
            }),
            Run("evolution",true,async (add,ct)=>{
                if(string.IsNullOrWhiteSpace(evolution.Key)){add("Integración","Sin configurar · respaldo wa.me",HealthRules.Evolution(false));return;}
                var data=await evolution.Request(HttpMethod.Get,"instance/fetchInstances",null,ct);
                if(data is not System.Text.Json.Nodes.JsonArray list)throw new InvalidOperationException();
                add("Instancias conectadas",list.Count(x=>x?["connectionStatus"]?.ToString()=="open")+" de "+list.Count,ok);
            }),
            Run("jobs",false,(add,ct)=>{
                var storage=provider.GetService<JobStorage>();
                if(storage==null){add("Procesamiento","Deshabilitado","Aviso");return Task.CompletedTask;}
                var stats=storage.GetMonitoringApi().GetStatistics();
                add("Servidores",stats.Servers.ToString(),stats.Servers>0?ok:"Caído");
                add("En cola",stats.Enqueued.ToString(),ok);
                add("Fallidas",stats.Failed.ToString(),stats.Failed>0?"Aviso":ok);
                return Task.CompletedTask;
            }),
            Run("signal",false,async (add,ct)=>{
                using var r=await clients.CreateClient().PostAsync("http://localhost:8080/hubs/soporte/negotiate?negotiateVersion=1",null,ct);
                var auth=(int)r.StatusCode==401;
                add("Negociación",auth?"Protegida por sesión":"HTTP "+(int)r.StatusCode,auth||r.IsSuccessStatusCode?ok:"Caído");
                add("Hub de soporte",provider.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<SupportHub>>().Clients!=null?"Registrado":"No disponible",ok);
            }),
            Run("push",true,(add,ct)=>{
                var key=config["Push:Key"];
                if(string.IsNullOrWhiteSpace(key))add("VAPID","Sin configurar","Aviso");
                else {
                    using var signer=System.Security.Cryptography.ECDsa.Create();
                    signer.ImportPkcs8PrivateKey(Convert.FromBase64String(key),out _);
                    add("VAPID","Firma local",signer.SignData(new byte[]{1},System.Security.Cryptography.HashAlgorithmName.SHA256).Length>0?ok:"Caído");
                }
                return Task.CompletedTask;
            }),
            Run("files",false,async (add,ct)=>{
                var path=Path.Combine(Path.GetTempPath(),Path.GetRandomFileName());
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
                await file.WriteAsync(new byte[]{42},ct);file.Position=0;
                var readable=file.ReadByte()==42;
                add("Escritura y lectura",readable?"Correcta":"Falló",readable?ok:"Caído");
                var free=new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace/1073741824d;
                add("Disco libre",$"{free:N1} GB",HealthRules.Disk(free));
                var store=provider.GetRequiredService<IFileStore>();
                if(!store.Enabled){add("Fotos","En la base de datos",ok);return;}
                try{await store.CheckAsync(ct);add("Fotos en Amazon S3","Responde",ok);}
                catch(FileStoreException){add("Fotos en Amazon S3","No responde o no da permiso","Caído");}
                // Contexto propio: las demás verificaciones usan el suyo a la vez.
                await using var scope=provider.CreateAsyncScope();
                add("Fotos por pasar a S3",(await MoveFilesJob.PendingAsync((NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>(),ct)).ToString(),ok);
            }),
            Run("maps",true,async (add,ct)=>{
                using var r=await clients.CreateClient().GetAsync("https://tiles.openfreemap.org/styles/liberty",ct);
                r.EnsureSuccessStatusCode();
                var style=await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
                add("Estilo Liberty",style.GetProperty("layers").GetArrayLength()+" capas",ok);
            }));
    }
}
