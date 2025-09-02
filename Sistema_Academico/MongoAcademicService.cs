// MongoAcademicService.cs
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Sistema_Academico
{
    /// <summary>
    /// Servicio para escribir/leer respaldos en MongoDB.
    /// - Colección "respaldo_academico": eventos y snapshots (_tipo, _ts).
    /// - Colección "pendientes_sync": cola para reintentos cuando MySQL vuelve.
    /// - Login offline: obtiene snapshot de usuario y/o su SHA-256 para validar sin MySQL.
    /// </summary>
    public sealed class MongoAcademicService
    {
        private readonly MongoClient _client;
        private readonly IMongoDatabase _db;
        private volatile bool _indexesEnsured;

        // =============== CTOR / FACTORY =================

        public MongoAcademicService(string connectionString, string databaseName)
        {
            var settings = MongoClientSettings.FromConnectionString(connectionString);
            settings.ServerApi = new ServerApi(ServerApiVersion.V1);
            _client = new MongoClient(settings);
            _db = _client.GetDatabase(databaseName);
        }

        /// <summary>
        /// Crea el servicio leyendo ATLAS_CONN y ATLAS_DB (con valores por defecto para DEV).
        /// </summary>
        public static MongoAcademicService? TryCreateFromEnv()
        {
            var cs = Environment.GetEnvironmentVariable("ATLAS_CONN");
            var db = Environment.GetEnvironmentVariable("ATLAS_DB");

            // ⚠️ Fallback unificado con Program.cs
            if (string.IsNullOrWhiteSpace(cs))
                cs = "mongodb+srv://mt5749654:i6pVuswQI98p7QeS@cluster0.4g4q0bv.mongodb.net/?retryWrites=true&w=majority&appName=Cluster0";
            if (string.IsNullOrWhiteSpace(db))
                db = "SistemaAcademico";

            try
            {
                var svc = new MongoAcademicService(cs!, db!);

                // Validar conexión sin capturar el contexto de sincronización
                if (!svc.PingAsync().ConfigureAwait(false).GetAwaiter().GetResult())
                {
                    Console.WriteLine("[Mongo] Ping fallido.");
                    return null;
                }

                svc.EnsureIndexesSafe();
                Console.WriteLine("[Mongo] Conexión OK.");
                return svc;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Mongo] Error al conectar: {ex.Message}");
                return null;
            }
        }

        // =============== COLECCIONES ====================

        private IMongoCollection<BsonDocument> Respaldo =>
            _db.GetCollection<BsonDocument>("respaldo_academico");

        private IMongoCollection<BsonDocument> Pendientes =>
            _db.GetCollection<BsonDocument>("pendientes_sync");

        // =============== SALUD / ÍNDICES ================

        public async Task<bool> PingAsync()
        {
            try
            {
                await _db.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1))
                         .ConfigureAwait(false);
                return true;
            }
            catch { return false; }
        }

        private void EnsureIndexesSafe()
        {
            if (_indexesEnsured) return;

            try
            {
                // respaldo_academico: por tiempo y tipo
                Respaldo.Indexes.CreateOne(
                    new CreateIndexModel<BsonDocument>(
                        Builders<BsonDocument>.IndexKeys
                            .Descending("_ts")
                            .Ascending("_tipo")));

                // pendientes_sync: target+ts para reintentos FIFO
                Pendientes.Indexes.CreateOne(
                    new CreateIndexModel<BsonDocument>(
                        Builders<BsonDocument>.IndexKeys
                            .Ascending("target")
                            .Ascending("tsUtc")));

                _indexesEnsured = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Mongo] No se pudieron crear índices: {ex.Message}");
            }
        }

        // =============== HELPERS DE RESPALDO ============

        private async Task InsertRespaldoAsync(string tipo, BsonDocument payload)
        {
            payload["_tipo"] = tipo;
            payload["_ts"] = DateTime.UtcNow;
            await Respaldo.InsertOneAsync(payload).ConfigureAwait(false);
        }

        // =============== API DE RESPALDO =================

        public Task UpsertRolAsync(int mysqlId, string nombre) =>
            InsertRespaldoAsync("rol_upsert",
                new BsonDocument { { "mysqlId", mysqlId }, { "nombre", nombre } });

        public Task UpsertUsuarioAsync(int mysqlId, string cedula, string nombres, string apellidos,
                                       string correo, int rolId, bool activo,
                                       string? passwordSha256 = null, bool? mustChange = null, DateTime? passUpdatedAt = null)
        {
            var doc = new BsonDocument
            {
                { "mysqlId", mysqlId },
                { "cedula", cedula },
                { "nombres", nombres },
                { "apellidos", apellidos },
                { "correo", correo },
                { "rolId", rolId },
                { "activo", activo }
            };
            if (!string.IsNullOrEmpty(passwordSha256)) doc["passwordSha256"] = passwordSha256;
            if (mustChange.HasValue) doc["mustChange"] = mustChange.Value;
            if (passUpdatedAt.HasValue) doc["passUpdatedAt"] = passUpdatedAt.Value;

            return InsertRespaldoAsync("usuario_upsert", doc);
        }

        public Task UpdateUsuarioPasswordAsync(int mysqlId, string passwordSha256,
                                               bool? mustChange = null, DateTime? passUpdatedAt = null)
        {
            var doc = new BsonDocument
            {
                { "mysqlId", mysqlId },
                { "passwordSha256", passwordSha256 }
            };
            if (mustChange.HasValue) doc["mustChange"] = mustChange.Value;
            if (passUpdatedAt.HasValue) doc["passUpdatedAt"] = passUpdatedAt.Value;

            return InsertRespaldoAsync("usuario_password", doc);
        }

        public Task DeleteUsuarioAsync(int mysqlId) =>
            InsertRespaldoAsync("usuario_delete",
                new BsonDocument { { "mysqlId", mysqlId } });

        public Task UpsertAsignaturaAsync(int mysqlId, string codigo, string nombre,
                                          string descripcion, bool activa) =>
            InsertRespaldoAsync("asignatura_upsert",
                new BsonDocument
                {
                    { "mysqlId", mysqlId }, { "codigo", codigo }, { "nombre", nombre },
                    { "descripcion", descripcion }, { "activa", activa }
                });

        public Task DeleteAsignaturaAsync(int mysqlId) =>
            InsertRespaldoAsync("asignatura_delete",
                new BsonDocument { { "mysqlId", mysqlId } });

        public Task UpsertDocenteAsignaturaAsync(int docenteId, int asignaturaId) =>
            InsertRespaldoAsync("docente_asignatura_upsert",
                new BsonDocument { { "docenteId", docenteId }, { "asignaturaId", asignaturaId } });

        public Task UpsertMatriculaAsync(int estudianteId, int asignaturaId,
                                         DateTime? fecha, bool? estado)
        {
            var doc = new BsonDocument
            {
                { "estudianteId", estudianteId },
                { "asignaturaId", asignaturaId }
            };
            if (fecha.HasValue) doc["fecha"] = fecha.Value;
            if (estado.HasValue) doc["estado"] = estado.Value;

            return InsertRespaldoAsync("matricula_upsert", doc);
        }

        public Task InsertCalificacionAsync(int estudianteId, int asignaturaId,
                                            int docenteId, int parcialId, decimal nota) =>
            InsertRespaldoAsync("calificacion_insert",
                new BsonDocument
                {
                    { "estudianteId", estudianteId }, { "asignaturaId", asignaturaId },
                    { "docenteId", docenteId }, { "parcialId", parcialId }, { "nota", nota }
                });

        public Task InsertAsistenciaAsync(int estudianteId, int asignaturaId, int docenteId,
                                          DateTime fecha, int estadoId) =>
            InsertRespaldoAsync("asistencia_insert",
                new BsonDocument
                {
                    { "estudianteId", estudianteId }, { "asignaturaId", asignaturaId },
                    { "docenteId", docenteId }, { "fecha", fecha }, { "estadoId", estadoId }
                });

        public Task InsertTareaAsync(int asignaturaId, int docenteId, string titulo,
                                     string descripcion, DateTime fechaEntrega) =>
            InsertRespaldoAsync("tarea_insert",
                new BsonDocument
                {
                    { "asignaturaId", asignaturaId }, { "docenteId", docenteId },
                    { "titulo", titulo }, { "descripcion", descripcion }, { "fechaEntrega", fechaEntrega }
                });

        public Task InsertAuditoriaAsync(DateTime fechaUtc, string accion, string descripcion,
                                         int? usuarioId = null, string? usuarioTexto = null)
        {
            var doc = new BsonDocument
            {
                { "fechaUtc", fechaUtc },
                { "accion", accion },
                { "descripcion", descripcion }
            };
            if (usuarioId.HasValue) doc["usuarioId"] = usuarioId.Value;
            if (!string.IsNullOrEmpty(usuarioTexto)) doc["usuario"] = usuarioTexto;

            return InsertRespaldoAsync("auditoria", doc);
        }

        // ============ Eventos de certificados ============

        public Task InsertCertificadoEventoAsync(
            string evento, int estudianteId, int? tipoCertId = null, int? bytes = null,
            string? ruta = null, string? extra = null)
        {
            var doc = new BsonDocument
            {
                { "evento", evento },
                { "estudianteId", estudianteId }
            };
            if (tipoCertId.HasValue) doc["tipoCertId"] = tipoCertId.Value;
            if (bytes.HasValue) doc["bytes"] = bytes.Value;
            if (!string.IsNullOrWhiteSpace(ruta)) doc["ruta"] = ruta;
            if (!string.IsNullOrWhiteSpace(extra)) doc["extra"] = extra;

            return InsertRespaldoAsync("certificado_evt", doc);
        }

        // =============== Cola de pendientes ===============

        /// <summary>Encola una operación para reintentar contra SQL cuando vuelva.</summary>
        public async Task EnqueuePendingAsync(string target, string op, BsonDocument payload)
        {
            var doc = new BsonDocument
            {
                { "target", target },   // por ahora usamos "sql"
                { "op", op },           // ej: "guardar_nota", "registrar_asistencia"
                { "payload", payload },
                { "tsUtc", DateTime.UtcNow },
                { "retries", 0 }
            };
            await Pendientes.InsertOneAsync(doc).ConfigureAwait(false);
        }

        public async Task<List<BsonDocument>> ListPendingAsync(string target, int max = 100)
        {
            var filter = Builders<BsonDocument>.Filter.Eq("target", target);
            return await Pendientes.Find(filter)
                                   .Sort(Builders<BsonDocument>.Sort.Ascending("tsUtc"))
                                   .Limit(max)
                                   .ToListAsync()
                                   .ConfigureAwait(false);
        }

        public Task RemovePendingAsync(ObjectId id)
        {
            var filter = Builders<BsonDocument>.Filter.Eq("_id", id);
            return Pendientes.DeleteOneAsync(filter);
        }

        public Task IncrementRetryAsync(ObjectId id, string? lastError = null)
        {
            var update = Builders<BsonDocument>.Update
                .Inc("retries", 1)
                .Set("lastError", lastError ?? "");
            return Pendientes.UpdateOneAsync(
                Builders<BsonDocument>.Filter.Eq("_id", id), update);
        }

        // =============== LOGIN OFFLINE ===================

        /// <summary>
        /// Snapshot de usuario para usos generales (incluye SHA si está disponible).
        /// </summary>
        public sealed class UsuarioSnapshot
        {
            public int MysqlId { get; set; }
            public string Cedula { get; set; } = "";
            public string Correo { get; set; } = "";
            public string Nombres { get; set; } = "";
            public string Apellidos { get; set; } = "";
            public int RolId { get; set; }
            public bool Activo { get; set; } = true;
            public string? PasswordSha256 { get; set; }
        }

        /// <summary>
        /// Devuelve el último snapshot del usuario por cédula/correo/mysqlId,
        /// buscando también el último "usuario_password" si hace falta.
        /// </summary>
        public async Task<UsuarioSnapshot?> FindUsuarioSnapshotAsync(string usuario)
        {
            try
            {
                var baseF = Builders<BsonDocument>.Filter.Eq("_tipo", "usuario_upsert");

                var orList = new List<FilterDefinition<BsonDocument>>
                {
                    Builders<BsonDocument>.Filter.Eq("cedula", usuario),
                    Builders<BsonDocument>.Filter.Eq("correo", usuario),
                    Builders<BsonDocument>.Filter.Eq("correo", usuario.ToLowerInvariant())
                };
                if (int.TryParse(usuario, out var idNum))
                    orList.Add(Builders<BsonDocument>.Filter.Eq("mysqlId", idNum));

                var upsert = await Respaldo.Find(baseF & Builders<BsonDocument>.Filter.Or(orList))
                                           .Sort(Builders<BsonDocument>.Sort.Descending("_ts"))
                                           .Limit(1)
                                           .FirstOrDefaultAsync()
                                           .ConfigureAwait(false);

                if (upsert == null) return null;

                var snap = new UsuarioSnapshot
                {
                    MysqlId = upsert.TryGetValue("mysqlId", out var vId) ? vId.ToInt32() : 0,
                    Cedula = upsert.TryGetValue("cedula", out var vCed) ? vCed.AsString : "",
                    Correo = upsert.TryGetValue("correo", out var vCor) ? vCor.AsString : "",
                    Nombres = upsert.TryGetValue("nombres", out var vNom) ? vNom.AsString : "",
                    Apellidos = upsert.TryGetValue("apellidos", out var vApe) ? vApe.AsString : "",
                    RolId = upsert.TryGetValue("rolId", out var vRol) ? vRol.ToInt32() : 1,
                    Activo = upsert.TryGetValue("activo", out var vAct) && vAct.IsBoolean ? vAct.AsBoolean : true,
                    PasswordSha256 = upsert.TryGetValue("passwordSha256", out var vPwd) ? vPwd.AsString : null
                };

                if (string.IsNullOrWhiteSpace(snap.PasswordSha256) && snap.MysqlId > 0)
                {
                    var fPwd = Builders<BsonDocument>.Filter.Eq("_tipo", "usuario_password") &
                               Builders<BsonDocument>.Filter.Eq("mysqlId", snap.MysqlId);

                    var lastPwd = await Respaldo.Find(fPwd)
                                                .Sort(Builders<BsonDocument>.Sort.Descending("_ts"))
                                                .Limit(1)
                                                .FirstOrDefaultAsync()
                                                .ConfigureAwait(false);

                    if (lastPwd != null && lastPwd.TryGetValue("passwordSha256", out var v))
                        snap.PasswordSha256 = v.AsString;
                }

                return snap;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Versión ligera: devuelve tupla con datos esenciales + SHA para que el caller valide la contraseña.
        /// Ahora busca por cédula, correo (case-insensitive) o mysqlId si escriben un número.
        /// </summary>
        public async Task<(int mysqlId, string nombre, int rolId, string? passwordSha256)?>
            FindUserForOfflineLoginAsync(string usuario)
        {
            try
            {
                var baseF = Builders<BsonDocument>.Filter.Eq("_tipo", "usuario_upsert");

                var orList = new List<FilterDefinition<BsonDocument>>
                {
                    Builders<BsonDocument>.Filter.Eq("cedula", usuario),
                    Builders<BsonDocument>.Filter.Eq("correo", usuario),
                    Builders<BsonDocument>.Filter.Eq("correo", usuario.ToLowerInvariant())
                };
                if (int.TryParse(usuario, out var idNum))
                    orList.Add(Builders<BsonDocument>.Filter.Eq("mysqlId", idNum));

                var doc = await Respaldo.Find(baseF & Builders<BsonDocument>.Filter.Or(orList))
                                        .Sort(Builders<BsonDocument>.Sort.Descending("_ts"))
                                        .Limit(1)
                                        .FirstOrDefaultAsync()
                                        .ConfigureAwait(false);

                if (doc == null) return null;

                int mysqlId = doc.TryGetValue("mysqlId", out var vId) ? vId.ToInt32() : 0;
                string nombres = doc.TryGetValue("nombres", out var vn) ? vn.AsString : "";
                string apellidos = doc.TryGetValue("apellidos", out var va) ? va.AsString : "";
                int rolId = doc.TryGetValue("rolId", out var vr) ? vr.ToInt32() : 3;

                string? pwd = doc.TryGetValue("passwordSha256", out var vpwd) ? vpwd.AsString : null;

                if (string.IsNullOrWhiteSpace(pwd) && mysqlId > 0)
                {
                    var fPwd = Builders<BsonDocument>.Filter.Eq("_tipo", "usuario_password") &
                               Builders<BsonDocument>.Filter.Eq("mysqlId", mysqlId);

                    var docPwd = await Respaldo.Find(fPwd)
                                               .Sort(Builders<BsonDocument>.Sort.Descending("_ts"))
                                               .Limit(1)
                                               .FirstOrDefaultAsync()
                                               .ConfigureAwait(false);

                    if (docPwd != null && docPwd.TryGetValue("passwordSha256", out var vPwd2))
                        pwd = vPwd2.AsString;
                }

                return (mysqlId, $"{nombres} {apellidos}".Trim(), rolId, pwd);
            }
            catch
            {
                return null;
            }
        }
    }
}