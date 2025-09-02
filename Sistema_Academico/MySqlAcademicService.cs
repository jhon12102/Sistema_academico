// MySqlAcademicService.cs
using System;
using System.Collections.Generic;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Linq; // Distinct/Select
using MySql.Data.MySqlClient;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Sistema_Academico
{
    public class MySqlAcademicService
    {
        // ======================== CONEXIÓN ========================
        private readonly string _cs =
            "Server=127.0.0.1;Port=3306;Database=sistema_academico;Uid=root;Pwd=;SslMode=None;";

        // ======= Respaldo en Mongo (opcional; si no conecta, se ignora) =======
        private readonly MongoAcademicService? _mongo;

        public MySqlAcademicService()
        {
            _mongo = MongoAcademicService.TryCreateFromEnv();
            if (_mongo == null)
                Console.WriteLine("No se pudo conectar a MongoDB. Revisa las variables de entorno y la cadena de conexión.");
            else
                Console.WriteLine("Conexión a MongoDB OK.");
        }

        public MySqlAcademicService(string connectionString)
        {
            _cs = connectionString;
            _mongo = MongoAcademicService.TryCreateFromEnv();
            if (_mongo == null)
                Console.WriteLine("No se pudo conectar a MongoDB. Revisa las variables de entorno y la cadena de conexión.");
            else
                Console.WriteLine("Conexión a MongoDB OK.");
        }

        private async Task<MySqlConnection> AbrirConexionAsync()
        {
            var cn = new MySqlConnection(_cs);
            await cn.OpenAsync();
            return cn;
        }

        public async Task<bool> PingSqlAsync()
        {
            try
            {
                using var cn = await AbrirConexionAsync();
                using var cmd = new MySqlCommand("SELECT 1;", cn);
                return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
            }
            catch { return false; }
        }

        // ===== Helper seguro para llamadas a Mongo =====
        private Task TryMongo(Func<MongoAcademicService, Task> op)
        {
            if (_mongo == null) return Task.CompletedTask;   // si no hay Mongo, no hacemos nada
            return _TryMongo(op);
        }
        private async Task _TryMongo(Func<MongoAcademicService, Task> op)
        {
            try { await op(_mongo!); }
            catch (Exception ex)
            {
                Console.WriteLine($"[Mongo] Error: {ex.Message}");
            }
        }

        // ======================== UTILITIES ======================
        private static async Task<bool> ColumnaExisteAsync(MySqlConnection cn, string tabla, string columna)
        {
            const string sql = @"
                SELECT 1
                FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_SCHEMA = DATABASE()
                  AND TABLE_NAME = @t
                  AND COLUMN_NAME = @c
                LIMIT 1;";
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@t", tabla);
            cmd.Parameters.AddWithValue("@c", columna);
            return (await cmd.ExecuteScalarAsync()) != null;
        }

        private static async Task<bool> TablaExisteAsync(MySqlConnection cn, string tabla)
        {
            const string sql = @"
                SELECT 1
                FROM INFORMATION_SCHEMA.TABLES
                WHERE TABLE_SCHEMA = DATABASE()
                  AND TABLE_NAME = @t
                LIMIT 1;";
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@t", tabla);
            return (await cmd.ExecuteScalarAsync()) != null;
        }

        public static string GenerarPasswordTemporal(int length = 8)
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789@$#";
            using var rng = RandomNumberGenerator.Create();
            var data = new byte[length];
            rng.GetBytes(data);
            var sb = new StringBuilder(length);
            foreach (var b in data) sb.Append(alphabet[b % alphabet.Length]);
            return sb.ToString();
        }

        private static string Sha256Upper(string s)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash) sb.Append(b.ToString("X2"));
            return sb.ToString();
        }

        // ========================== LOGIN =========================
        public async Task<(int id, string nombre, int rolId, string rolNombre)?> LoginAsync(string usuario, string contraseña)
        {
            using var cn = await AbrirConexionAsync();

            const string q1 = @"
                SELECT u.id, CONCAT(u.nombres,' ',u.apellidos) nombre, r.id rolId, r.nombre rolNombre
                FROM usuarios u
                JOIN roles r ON r.id = u.rol_id
                WHERE (u.correo=@u OR u.cedula=@u)
                  AND u.estado=1
                  AND u.contraseña = UPPER(SHA2(@p,256))
                LIMIT 1;";
            using (var cmd = new MySqlCommand(q1, cn))
            {
                cmd.Parameters.AddWithValue("@u", usuario.Trim());
                cmd.Parameters.AddWithValue("@p", contraseña);
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                    return (rd.GetInt32("id"), rd.GetString("nombre"), rd.GetInt32("rolId"), rd.GetString("rolNombre"));
            }

            const string q2 = @"
                SELECT u.id, CONCAT(u.nombres,' ',u.apellidos) nombre, r.id rolId, r.nombre rolNombre
                FROM usuarios u
                JOIN roles r ON r.id = u.rol_id
                WHERE (u.correo=@u OR u.cedula=@u)
                  AND u.estado=1
                  AND u.contraseña = @p
                LIMIT 1;";
            using (var cmd = new MySqlCommand(q2, cn))
            {
                cmd.Parameters.AddWithValue("@u", usuario.Trim());
                cmd.Parameters.AddWithValue("@p", contraseña);
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    int id = rd.GetInt32("id");
                    string nombre = rd.GetString("nombre");
                    int rolId = rd.GetInt32("rolId");
                    string rolNombre = rd.GetString("rolNombre");
                    rd.Close();

                    using var up = new MySqlCommand("UPDATE usuarios SET contraseña=UPPER(SHA2(@p,256)) WHERE id=@id;", cn);
                    up.Parameters.AddWithValue("@p", contraseña);
                    up.Parameters.AddWithValue("@id", id);
                    await up.ExecuteNonQueryAsync();

                    await TryMongo(m => m.UpdateUsuarioPasswordAsync(id, Sha256Upper(contraseña), null, DateTime.UtcNow));

                    return (id, nombre, rolId, rolNombre);
                }
            }

            return null;
        }

        /// <summary>
        /// Login con compatibilidad must_change. Si MySQL falla, intenta login OFFLINE con Mongo (mustChange = false).
        /// </summary>
        public async Task<(int id, string nombre, int rolId, string rolNombre, bool mustChange)?>
            LoginWithMustChangeAsync(string usuario, string contraseña)
        {
            try
            {
                using var cn = await AbrirConexionAsync();
                bool tieneMust = await ColumnaExisteAsync(cn, "usuarios", "must_change");

                var sql = new StringBuilder();
                sql.Append(@"
                    SELECT u.id,
                           CONCAT(u.nombres,' ',u.apellidos) AS nombre,
                           r.id AS rolId,
                           r.nombre AS rolNombre");
                sql.Append(tieneMust ? ", u.must_change" : ", 0 AS must_change");
                sql.Append(@"
                    FROM usuarios u
                    JOIN roles r ON r.id = u.rol_id
                    WHERE (u.correo = @u OR u.cedula = @u)
                      AND (
                            u.contraseña = UPPER(SHA2(@p,256))
                         OR u.contraseña = @p
                         OR u.contraseña = MD5(@p)
                      )
                      AND (u.estado = 1 OR u.estado IS NULL)
                    LIMIT 1;");

                using var cmd = new MySqlCommand(sql.ToString(), cn);
                cmd.Parameters.AddWithValue("@u", usuario.Trim());
                cmd.Parameters.AddWithValue("@p", contraseña);

                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    return (rd.GetInt32("id"),
                            rd.GetString("nombre"),
                            rd.GetInt32("rolId"),
                            rd.GetString("rolNombre"),
                            rd.GetBoolean("must_change"));
                }

                return null;
            }
            catch
            {
                // Fallback OFFLINE (Mongo snapshot)
                var off = await LoginOfflineAsync(usuario, contraseña);
                if (off.HasValue)
                {
                    var (id, nombre, rolId, rolNombre) = off.Value;
                    return (id, nombre, rolId, rolNombre, false);
                }
                throw; // deja que la UI muestre el mensaje de error de conexión
            }
        }

        // ==================== USUARIOS (ADMIN) ====================
        public async Task<List<(int id, string nombre)>> GetRolesAsync()
        {
            const string sql = "SELECT id, nombre FROM roles ORDER BY id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync())
            {
                var id = rd.GetInt32("id");
                var nombre = rd.GetString("nombre");
                list.Add((id, nombre));

                await TryMongo(m => m.UpsertRolAsync(id, nombre));
            }
            return list;
        }

        public async Task<DataTable> BuscarUsuariosAsync(string? texto)
        {
            const string sql = @"
                SELECT u.id, u.cedula, u.nombres, u.apellidos, u.correo,
                       r.nombre AS rol, u.rol_id, u.estado, u.fecha_creacion
                FROM usuarios u
                JOIN roles r ON r.id = u.rol_id
                WHERE (@t IS NULL OR @t = '' 
                       OR u.cedula    LIKE CONCAT('%', @t, '%') 
                       OR u.nombres   LIKE CONCAT('%', @t, '%') 
                       OR u.apellidos LIKE CONCAT('%', @t, '%') 
                       OR u.correo    LIKE CONCAT('%', @t, '%'))
                ORDER BY u.id DESC;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@t", texto ?? "");
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        // ========== VALIDACIONES DE USUARIO ==========
        private static bool ValidarCedula(string cedula)
            => Regex.IsMatch(cedula, @"^\d{10}$");

        private static bool ValidarNombre(string nombre)
            => Regex.IsMatch(nombre, @"^[A-Za-zÁÉÍÓÚáéíóúÑñ\s]+$");

        private static bool ValidarCorreo(string correo)
            => Regex.IsMatch(correo, @"^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$");

        // ========== INSERCIONES / USUARIOS ==========
        public async Task<(int id, string tempPass)> InsertUsuarioConTempAsync(
            string cedula, string nombres, string apellidos, string correo, int rolId, bool activo)
        {
            if (!ValidarCedula(cedula))
                throw new ArgumentException("La cédula debe tener exactamente 10 dígitos numéricos.");
            if (!ValidarNombre(nombres))
                throw new ArgumentException("El nombre solo debe contener letras y espacios.");
            if (!ValidarNombre(apellidos))
                throw new ArgumentException("El apellido solo debe contener letras y espacios.");
            if (!ValidarCorreo(correo))
                throw new ArgumentException("El correo no tiene un formato válido.");

            using var cn = await AbrirConexionAsync();
            bool tieneMust = await ColumnaExisteAsync(cn, "usuarios", "must_change");

            var temp = GenerarPasswordTemporal();

            string sql = tieneMust
                ? @"INSERT INTO usuarios (cedula, nombres, apellidos, correo, contraseña, must_change, rol_id, estado, fecha_creacion)
                    VALUES (@ced,@nom,@ape,@cor,UPPER(SHA2(@pass,256)),1,@rol,@est,NOW());
                    SELECT LAST_INSERT_ID();"
                : @"INSERT INTO usuarios (cedula, nombres, apellidos, correo, contraseña, rol_id, estado, fecha_creacion)
                    VALUES (@ced,@nom,@ape,@cor,UPPER(SHA2(@pass,256)),@rol,@est,NOW());
                    SELECT LAST_INSERT_ID();";

            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@ced", cedula.Trim());
            cmd.Parameters.AddWithValue("@nom", nombres.Trim());
            cmd.Parameters.AddWithValue("@ape", apellidos.Trim());
            cmd.Parameters.AddWithValue("@cor", correo.Trim());
            cmd.Parameters.AddWithValue("@pass", temp);
            cmd.Parameters.AddWithValue("@rol", rolId);
            cmd.Parameters.AddWithValue("@est", activo ? 1 : 0);
            var id = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            await TryMongo(m => m.UpsertUsuarioAsync(id, cedula, nombres, apellidos, correo, rolId, activo, Sha256Upper(temp), true, DateTime.UtcNow));

            return (id, temp);
        }

        public async Task<int> InsertUsuarioAsync(
            string cedula, string nombres, string apellidos, string correo,
            string passwordPlano, int rolId, bool activo, bool mustChange = false)
        {
            if (!ValidarCedula(cedula))
                throw new ArgumentException("La cédula debe tener exactamente 10 dígitos numéricos.");
            if (!ValidarNombre(nombres))
                throw new ArgumentException("El nombre solo debe contener letras y espacios.");
            if (!ValidarNombre(apellidos))
                throw new ArgumentException("El apellido solo debe contener letras y espacios.");
            if (!ValidarCorreo(correo))
                throw new ArgumentException("El correo no tiene un formato válido.");

            using var cn = await AbrirConexionAsync();
            bool tieneMust = await ColumnaExisteAsync(cn, "usuarios", "must_change");

            string sql = tieneMust
                ? @"INSERT INTO usuarios (cedula, nombres, apellidos, correo, contraseña, must_change, rol_id, estado, fecha_creacion)
                    VALUES (@ced,@nom,@ape,@cor,UPPER(SHA2(@pass,256)),@must,@rol,@est,NOW());
                    SELECT LAST_INSERT_ID();"
                : @"INSERT INTO usuarios (cedula, nombres, apellidos, correo, contraseña, rol_id, estado, fecha_creacion)
                    VALUES (@ced,@nom,@ape,@cor,UPPER(SHA2(@pass,256)),@rol,@est,NOW());
                    SELECT LAST_INSERT_ID();";

            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@ced", cedula);
            cmd.Parameters.AddWithValue("@nom", nombres);
            cmd.Parameters.AddWithValue("@ape", apellidos);
            cmd.Parameters.AddWithValue("@cor", correo);
            cmd.Parameters.AddWithValue("@pass", passwordPlano);
            if (tieneMust) cmd.Parameters.AddWithValue("@must", mustChange ? 1 : 0);
            cmd.Parameters.AddWithValue("@rol", rolId);
            cmd.Parameters.AddWithValue("@est", activo ? 1 : 0);
            var id = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            await TryMongo(m => m.UpsertUsuarioAsync(id, cedula, nombres, apellidos, correo, rolId, activo, Sha256Upper(passwordPlano), mustChange, DateTime.UtcNow));

            return id;
        }

        public async Task UpdateUsuarioAsync(int id, string cedula, string nombres, string apellidos, string correo, int rolId, bool activo)
        {
            const string sql = @"
                UPDATE usuarios 
                   SET cedula=@ced, nombres=@nom, apellidos=@ape, correo=@cor, rol_id=@rol, estado=@est
                 WHERE id=@id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@ced", cedula);
            cmd.Parameters.AddWithValue("@nom", nombres);
            cmd.Parameters.AddWithValue("@ape", apellidos);
            cmd.Parameters.AddWithValue("@cor", correo);
            cmd.Parameters.AddWithValue("@rol", rolId);
            cmd.Parameters.AddWithValue("@est", activo ? 1 : 0);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpsertUsuarioAsync(id, cedula, nombres, apellidos, correo, rolId, activo));
        }

        public async Task DeleteUsuarioAsync(int id)
        {
            const string sql = "DELETE FROM usuarios WHERE id=@id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.DeleteUsuarioAsync(id));
        }

        public async Task<string> ResetPasswordTemporalAsync(int id)
        {
            using var cn = await AbrirConexionAsync();
            bool tieneMust = await ColumnaExisteAsync(cn, "usuarios", "must_change");
            bool tieneUpd = await ColumnaExisteAsync(cn, "usuarios", "pass_updated_at");

            var temp = GenerarPasswordTemporal();

            var sb = new StringBuilder("UPDATE usuarios SET contraseña = UPPER(SHA2(@p,256))");
            if (tieneMust) sb.Append(", must_change = 1");
            if (tieneUpd) sb.Append(", pass_updated_at = NOW()");
            sb.Append(" WHERE id=@id;");

            using var cmd = new MySqlCommand(sb.ToString(), cn);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@p", temp);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpdateUsuarioPasswordAsync(id, Sha256Upper(temp), true, DateTime.UtcNow));
            return temp;
        }

        public async Task ResetPasswordAsync(int id, string nuevo = "123456", bool mustChange = true)
        {
            using var cn = await AbrirConexionAsync();
            bool tieneMust = await ColumnaExisteAsync(cn, "usuarios", "must_change");
            bool tieneUpd = await ColumnaExisteAsync(cn, "usuarios", "pass_updated_at");

            var sb = new StringBuilder("UPDATE usuarios SET contraseña = UPPER(SHA2(@p,256))");
            if (tieneMust) sb.Append(", must_change = @m");
            if (tieneUpd) sb.Append(", pass_updated_at = NOW()");
            sb.Append(" WHERE id=@id;");

            using var cmd = new MySqlCommand(sb.ToString(), cn);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@p", nuevo);
            if (tieneMust) cmd.Parameters.AddWithValue("@m", mustChange ? 1 : 0);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpdateUsuarioPasswordAsync(id, Sha256Upper(nuevo), mustChange, DateTime.UtcNow));
        }

        public async Task<bool> CambiarPasswordAsync(int usuarioId, string passActual, string passNueva)
        {
            using var cn = await AbrirConexionAsync();

            const string sel = @"
                SELECT 1 FROM usuarios 
                 WHERE id=@id AND (
                       contraseña = @a
                    OR contraseña = UPPER(SHA2(@a,256))
                    OR contraseña = MD5(@a)
                 ) LIMIT 1;";
            using (var v = new MySqlCommand(sel, cn))
            {
                v.Parameters.AddWithValue("@id", usuarioId);
                v.Parameters.AddWithValue("@a", passActual);
                if (await v.ExecuteScalarAsync() == null) return false;
            }

            bool tieneMust = await ColumnaExisteAsync(cn, "usuarios", "must_change");
            bool tieneUpd = await ColumnaExisteAsync(cn, "usuarios", "pass_updated_at");

            var sb = new StringBuilder("UPDATE usuarios SET contraseña = UPPER(SHA2(@n,256))");
            if (tieneMust) sb.Append(", must_change = 0");
            if (tieneUpd) sb.Append(", pass_updated_at = NOW()");
            sb.Append(" WHERE id=@id;");

            using var cmd = new MySqlCommand(sb.ToString(), cn);
            cmd.Parameters.AddWithValue("@id", usuarioId);
            cmd.Parameters.AddWithValue("@n", passNueva);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpdateUsuarioPasswordAsync(usuarioId, Sha256Upper(passNueva), false, DateTime.UtcNow));
            return true;
        }

        // ========================== DOCENTE =======================
        public async Task<List<(int id, string nombre)>> GetParcialesAsync()
        {
            const string sql = "SELECT id, nombre FROM parciales ORDER BY id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync()) list.Add((rd.GetInt32("id"), rd.GetString("nombre")));
            return list;
        }

        public async Task<List<(int id, string nombre)>> GetEstadosAsistenciaAsync()
        {
            const string sql = "SELECT id, nombre FROM estado_asistencia ORDER BY id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync()) list.Add((rd.GetInt32("id"), rd.GetString("nombre")));
            return list;
        }

        public async Task<List<(int id, string nombre)>> GetAsignaturasDocenteAsync(int docenteId)
        {
            const string sql = @"
                SELECT a.id, a.nombre
                  FROM horarios h
                  JOIN asignaturas a ON a.id = h.asignatura_id
                 WHERE h.docente_id = @docenteId
              GROUP BY a.id, a.nombre
              ORDER BY a.nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@docenteId", docenteId);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync()) list.Add((rd.GetInt32("id"), rd.GetString("nombre")));
            return list;
        }

        public async Task<List<string>> GetAccionesAuditoriaAsync()
        {
            const string sql = "SELECT DISTINCT accion FROM auditoria ORDER BY accion;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            using var rd = await cmd.ExecuteReaderAsync();

            var list = new List<string>();
            while (await rd.ReadAsync()) list.Add(rd.GetString(0));
            return list;
        }

        public async Task<List<(int id, string nombre)>> GetEstudiantesPorAsignaturaAsync(int asignaturaId)
        {
            const string sql = @"
                SELECT u.id, CONCAT(u.nombres,' ',u.apellidos) AS nombre
                  FROM matriculas m
                  JOIN usuarios u ON u.id = m.estudiante_id
                 WHERE m.asignatura_id = @asignaturaId
              ORDER BY nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@asignaturaId", asignaturaId);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync()) list.Add((rd.GetInt32("id"), rd.GetString("nombre")));
            return list;
        }

        public async Task GuardarNotaAsync(int estudianteId, int asignaturaId, int docenteId, int parcialId, decimal nota,
                                           int? actorId = null, string? actorTexto = null)
        {
            try
            {
                await GuardarNotaSqlOnlyAsync(estudianteId, asignaturaId, docenteId, parcialId, nota);

                await TryMongo(m => m.InsertCalificacionAsync(estudianteId, asignaturaId, docenteId, parcialId, nota));
                using var cn = await AbrirConexionAsync();
                await LogAuditoriaAsync(cn, actorId, actorTexto, "guardar_nota",
                    $"Est {estudianteId} asig {asignaturaId} parc {parcialId} nota {nota}");
            }
            catch
            {
                // SQL caído → respaldo + encolar para replay
                await TryMongo(m => m.InsertCalificacionAsync(estudianteId, asignaturaId, docenteId, parcialId, nota));
                await TryMongo(m => m.EnqueuePendingAsync("sql", "guardar_nota", new BsonDocument
                {
                    { "estudianteId", estudianteId },
                    { "asignaturaId", asignaturaId },
                    { "docenteId", docenteId },
                    { "parcialId", parcialId },
                    { "nota", (double)nota }
                }));
            }
        }

        public async Task RegistrarAsistenciaAsync(int estudianteId, int asignaturaId, int docenteId, DateTime fecha, int estadoId,
                                                   int? actorId = null, string? actorTexto = null)
        {
            try
            {
                await RegistrarAsistenciaSqlOnlyAsync(estudianteId, asignaturaId, docenteId, fecha, estadoId);

                await TryMongo(m => m.InsertAsistenciaAsync(estudianteId, asignaturaId, docenteId, fecha.Date, estadoId));
                using var cn = await AbrirConexionAsync();
                await LogAuditoriaAsync(cn, actorId, actorTexto, "registro_asistencia",
                    $"Est {estudianteId} en asig {asignaturaId} estado {estadoId} fecha {fecha:yyyy-MM-dd}");
            }
            catch
            {
                await TryMongo(m => m.InsertAsistenciaAsync(estudianteId, asignaturaId, docenteId, fecha.Date, estadoId));
                await TryMongo(m => m.EnqueuePendingAsync("sql", "registrar_asistencia", new BsonDocument
                {
                    { "estudianteId", estudianteId },
                    { "asignaturaId", asignaturaId },
                    { "docenteId", docenteId },
                    { "fecha", fecha.ToUniversalTime() },
                    { "estadoId", estadoId }
                }));
            }
        }

        public async Task AsignarTareaAsync(int asignaturaId, int docenteId, string titulo, string descripcion, DateTime fechaEntrega,
                                            int? actorId = null, string? actorTexto = null)
        {
            try
            {
                await AsignarTareaSqlOnlyAsync(asignaturaId, docenteId, titulo, descripcion, fechaEntrega);

                await TryMongo(m => m.InsertTareaAsync(asignaturaId, docenteId, titulo, descripcion, fechaEntrega.Date));
                using var cn = await AbrirConexionAsync();
                await LogAuditoriaAsync(cn, actorId, actorTexto, "asignar_tarea",
                    $"Tarea '{titulo}' para asig {asignaturaId} por docente {docenteId}");
            }
            catch
            {
                await TryMongo(m => m.InsertTareaAsync(asignaturaId, docenteId, titulo, descripcion, fechaEntrega.Date));
                await TryMongo(m => m.EnqueuePendingAsync("sql", "asignar_tarea", new BsonDocument
                {
                    { "asignaturaId", asignaturaId },
                    { "docenteId", docenteId },
                    { "titulo", titulo },
                    { "descripcion", descripcion },
                    { "fechaEntrega", fechaEntrega.ToUniversalTime() }
                }));
            }
        }

        public async Task<int> SubirCertificadoAsync(int estudianteId, int tipoCertId, byte[] pdf)
        {
            try
            {
                await SubirCertificadoSqlOnlyAsync(estudianteId, tipoCertId, pdf);
                await TryMongo(m => m.InsertCertificadoEventoAsync("subido", estudianteId, tipoCertId, pdf.Length));
                return 1;
            }
            catch
            {
                await TryMongo(m => m.EnqueuePendingAsync("sql", "subir_certificado", new BsonDocument
                {
                    { "estudianteId", estudianteId },
                    { "tipoCertId", tipoCertId },
                    { "pdfB64", Convert.ToBase64String(pdf) }
                }));
                return 0; // se subirá cuando SQL vuelva
            }
        }

        public async Task<int> CountCertificadosAsync(int estudianteId)
        {
            const string sql = "SELECT COUNT(*) FROM certificados WHERE estudiante_id=@id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@id", estudianteId);
            var result = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(result);
        }

        // ========================= ESTUDIANTE =====================
        public async Task<List<(int id, string nombre)>> GetAsignaturasEstudianteAsync(int estudianteId)
        {
            const string sql = @"
                SELECT a.id, a.nombre
                  FROM matriculas m
                  JOIN asignaturas a ON a.id = m.asignatura_id
                 WHERE m.estudiante_id = @estudianteId
              GROUP BY a.id, a.nombre
              ORDER BY a.nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@estudianteId", estudianteId);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync()) list.Add((rd.GetInt32("id"), rd.GetString("nombre")));
            return list;
        }

        public async Task<DataTable> GetNotasAsync(int estudianteId, int asignaturaId, int? parcialId)
        {
            var sql = @"
                SELECT p.nombre AS Parcial, c.nota AS Nota, c.fecha_registro AS Fecha
                  FROM calificaciones c
                  JOIN parciales p ON p.id = c.parcial_id
                 WHERE c.estudiante_id=@est AND c.asignatura_id=@asig";
            if (parcialId.HasValue) sql += " AND c.parcial_id=@parcial";
            sql += " ORDER BY p.id;";

            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@est", estudianteId);
            cmd.Parameters.AddWithValue("@asig", asignaturaId);
            if (parcialId.HasValue) cmd.Parameters.AddWithValue("@parcial", parcialId.Value);
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        public async Task<decimal?> GetPromedioAsync(int estudianteId, int asignaturaId)
        {
            const string sql = @"SELECT AVG(nota) FROM calificaciones WHERE estudiante_id=@e AND asignatura_id=@a;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@e", estudianteId);
            cmd.Parameters.AddWithValue("@a", asignaturaId);
            var obj = await cmd.ExecuteScalarAsync();
            return obj == DBNull.Value ? (decimal?)null : Convert.ToDecimal(obj);
        }

        public async Task<DataTable> GetTareasAsync(int asignaturaId)
        {
            const string sql = @"
                SELECT t.titulo AS Titulo, t.descripcion AS Descripcion, t.fecha_asignacion AS Asignada, t.fecha_entrega AS Entrega
                  FROM tareas t
                 WHERE t.asignatura_id=@id
              ORDER BY t.fecha_asignacion DESC;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@id", asignaturaId);
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        public async Task<List<(int id, string nombre)>> GetTiposCertificadosAsync()
        {
            const string sql = "SELECT id, nombre FROM tipos_certificados ORDER BY nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            using var rd = await cmd.ExecuteReaderAsync();
            var list = new List<(int, string)>();
            while (await rd.ReadAsync()) list.Add((rd.GetInt32("id"), rd.GetString("nombre")));
            return list;
        }

        public async Task<(byte[]? archivo, string sugerido)> DescargarCertificadoAsync(int estudianteId, int tipoCertId)
        {
            using var cn = await AbrirConexionAsync();

            // Detecta columna de fecha para ordenar
            bool hasGen = await ColumnaExisteAsync(cn, "certificados", "fecha_generado");
            bool hasFecha = await ColumnaExisteAsync(cn, "certificados", "fecha");

            string fechaCol = hasGen && hasFecha ? "COALESCE(fecha_generado, fecha)"
                            : hasGen ? "fecha_generado"
                            : hasFecha ? "fecha"
                            : "NOW()";

            string sql = $@"
        SELECT archivo,
               DATE_FORMAT({fechaCol}, '%Y%m%d') AS f
          FROM certificados
         WHERE estudiante_id = @e AND tipo_certificado_id = @t
      ORDER BY {fechaCol} DESC
         LIMIT 1;";

            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@e", estudianteId);
            cmd.Parameters.AddWithValue("@t", tipoCertId);

            using var rd = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            if (!await rd.ReadAsync())
            {
                await TryMongo(m => m.InsertCertificadoEventoAsync(
                    evento: "no_encontrado",
                    estudianteId: estudianteId,
                    tipoCertId: tipoCertId));

                return (null, $"cert_{estudianteId}_{tipoCertId}.pdf");
            }

            int ord = rd.GetOrdinal("archivo");
            if (await rd.IsDBNullAsync(ord))
            {
                await TryMongo(m => m.InsertCertificadoEventoAsync(
                    evento: "no_encontrado",
                    estudianteId: estudianteId,
                    tipoCertId: tipoCertId));

                return (null, $"cert_{estudianteId}_{tipoCertId}.pdf");
            }

            long len = rd.GetBytes(ord, 0, null, 0, 0);
            var buffer = new byte[len];

            long leidos = 0;
            const int paso = 81920;
            while (leidos < len)
            {
                int n = (int)Math.Min(paso, len - leidos);
                long c = rd.GetBytes(ord, leidos, buffer, (int)leidos, n);
                if (c <= 0) break;
                leidos += c;
            }

            string f = rd.IsDBNull(rd.GetOrdinal("f")) ? DateTime.UtcNow.ToString("yyyyMMdd") : rd.GetString("f");
            string sugerido = $"cert_{estudianteId}_{tipoCertId}_{f}.pdf";

            await TryMongo(m => m.InsertCertificadoEventoAsync(
                evento: "descargado",
                estudianteId: estudianteId,
                tipoCertId: tipoCertId,
                bytes: (int)len));

            return (buffer, sugerido);
        }

        // ======================= ASIGNATURAS CRUD =================
        public async Task<DataTable> BuscarAsignaturasAsync(string? filtro)
        {
            const string sql = @"
                SELECT id, codigo, nombre, descripcion, estado
                  FROM asignaturas
                 WHERE (@f IS NULL OR @f = '' 
                        OR codigo LIKE CONCAT('%',@f,'%') 
                        OR nombre LIKE CONCAT('%',@f,'%'))
              ORDER BY nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@f", filtro ?? "");
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        public async Task<int> InsertAsignaturaAsync(string codigo, string nombre, string descripcion, bool activa)
        {
            const string sql = @"
                INSERT INTO asignaturas (codigo, nombre, descripcion, estado)
                VALUES (@c,@n,@d,@e);
                SELECT LAST_INSERT_ID();";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@c", codigo);
            cmd.Parameters.AddWithValue("@n", nombre);
            cmd.Parameters.AddWithValue("@d", descripcion);
            cmd.Parameters.AddWithValue("@e", activa ? 1 : 0);
            var id = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            await TryMongo(m => m.UpsertAsignaturaAsync(id, codigo, nombre, descripcion, activa));
            return id;
        }

        public async Task UpdateAsignaturaAsync(int id, string codigo, string nombre, string descripcion, bool activa)
        {
            const string sql = @"
                UPDATE asignaturas
                   SET codigo=@c, nombre=@n, descripcion=@d, estado=@e
                 WHERE id=@id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@c", codigo);
            cmd.Parameters.AddWithValue("@n", nombre);
            cmd.Parameters.AddWithValue("@d", descripcion);
            cmd.Parameters.AddWithValue("@e", activa ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpsertAsignaturaAsync(id, codigo, nombre, descripcion, activa));
        }

        public async Task DeleteAsignaturaAsync(int id)
        {
            const string sql = "DELETE FROM asignaturas WHERE id=@id;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.DeleteAsignaturaAsync(id));
        }

        // ================== ASIGNACIÓN / MATRÍCULA =================
        public async Task AsignarDocenteAAsignaturaAsync(int docenteId, int asignaturaId,
                                                         int? actorId = null, string? actorTexto = null)
        {
            const string sql = @"
                INSERT INTO docente_asignatura (docente_id, asignatura_id)
                VALUES (@doc, @asig)
                ON DUPLICATE KEY UPDATE docente_id = VALUES(docente_id);";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@doc", docenteId);
            cmd.Parameters.AddWithValue("@asig", asignaturaId);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpsertDocenteAsignaturaAsync(docenteId, asignaturaId));

            await LogAuditoriaAsync(cn, actorId, actorTexto, "asignar_docente_asignatura",
                $"Doc {docenteId} -> asig {asignaturaId}");
        }

        public async Task MatricularEstudianteEnAsignaturaAsync(int estudianteId, int asignaturaId,
                                                                int? actorId = null, string? actorTexto = null)
        {
            using var cn = await AbrirConexionAsync();

            bool tieneFecha = await ColumnaExisteAsync(cn, "matriculas", "fecha");
            bool tieneEstado = await ColumnaExisteAsync(cn, "matriculas", "estado");

            string sql = tieneFecha && tieneEstado
                ? @"INSERT INTO matriculas (estudiante_id, asignatura_id, fecha, estado)
                    VALUES (@est, @asig, NOW(), 1)
                    ON DUPLICATE KEY UPDATE fecha = NOW(), estado = 1;"
                : @"INSERT INTO matriculas (estudiante_id, asignatura_id)
                    VALUES (@est, @asig)
                    ON DUPLICATE KEY UPDATE asignatura_id = VALUES(asignatura_id);";

            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@est", estudianteId);
            cmd.Parameters.AddWithValue("@asig", asignaturaId);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.UpsertMatriculaAsync(estudianteId, asignaturaId,
                    fecha: tieneFecha ? DateTime.UtcNow : null,
                    estado: tieneEstado ? true : (bool?)null));

            await LogAuditoriaAsync(cn, actorId, actorTexto, "matricular_estudiante",
                $"Est {estudianteId} -> asig {asignaturaId}");
        }

        // --------- Docente por asignatura ----------
        public async Task<string?> GetDocenteDeAsignaturaAsync(int asignaturaId)
        {
            using var cn = await AbrirConexionAsync();

            bool hasDA = await TablaExisteAsync(cn, "docente_asignatura");
            bool hasHor = await TablaExisteAsync(cn, "horarios");

            if (hasDA)
            {
                const string sql = @"
                    SELECT CONCAT(u.nombres,' ',u.apellidos)
                    FROM docente_asignatura da
                    JOIN usuarios u ON u.id = da.docente_id
                    WHERE da.asignatura_id = @a
                    LIMIT 1;";
                using var cmd = new MySqlCommand(sql, cn);
                cmd.Parameters.AddWithValue("@a", asignaturaId);
                var r = await cmd.ExecuteScalarAsync();
                return r?.ToString();
            }
            else if (hasHor)
            {
                const string sql = @"
                    SELECT CONCAT(u.nombres,' ',u.apellidos)
                    FROM horarios h
                    JOIN usuarios u ON u.id = h.docente_id
                    WHERE h.asignatura_id = @a
                    GROUP BY h.asignatura_id
                    LIMIT 1;";
                using var cmd = new MySqlCommand(sql, cn);
                cmd.Parameters.AddWithValue("@a", asignaturaId);
                var r = await cmd.ExecuteScalarAsync();
                return r?.ToString();
            }

            return null;
        }

        public async Task<Dictionary<int, string>> GetDocentesDeAsignaturasAsync(IEnumerable<int> asignaturaIds)
        {
            var map = new Dictionary<int, string>();
            var ids = asignaturaIds?.Distinct().ToArray() ?? Array.Empty<int>();
            if (ids.Length == 0) return map;

            using var cn = await AbrirConexionAsync();
            bool hasDA = await TablaExisteAsync(cn, "docente_asignatura");
            bool hasHor = await TablaExisteAsync(cn, "horarios");
            if (!hasDA && !hasHor) return map;

            string placeholders = string.Join(",", ids.Select((_, i) => $"@p{i}"));
            string sql;

            if (hasDA)
            {
                sql = $@"
                    SELECT da.asignatura_id AS asig_id,
                           CONCAT(u.nombres,' ',u.apellidos) AS docente
                    FROM docente_asignatura da
                    JOIN usuarios u ON u.id = da.docente_id
                    WHERE da.asignatura_id IN ({placeholders});";
            }
            else
            {
                sql = $@"
                    SELECT h.asignatura_id AS asig_id,
                           CONCAT(u.nombres,' ',u.apellidos) AS docente
                    FROM horarios h
                    JOIN usuarios u ON u.id = h.docente_id
                    WHERE h.asignatura_id IN ({placeholders})
                    GROUP BY h.asignatura_id;";
            }

            using var cmd = new MySqlCommand(sql, cn);
            for (int i = 0; i < ids.Length; i++)
                cmd.Parameters.AddWithValue($"@p{i}", ids[i]);

            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                int asig = rd.GetInt32("asig_id");
                string doc = rd["docente"]?.ToString() ?? "N/D";
                map[asig] = doc;
            }

            return map;
        }

        // ========================== REPORTES ======================
        public async Task<DataTable> ReportePromediosAsync(DateTime desde, DateTime hasta)
        {
            const string sql = @"
                SELECT a.codigo, a.nombre, AVG(c.nota) AS promedio
                  FROM calificaciones c
                  INNER JOIN asignaturas a ON a.id = c.asignatura_id
                 WHERE c.fecha_registro BETWEEN @d1 AND @d2
              GROUP BY a.codigo, a.nombre
              ORDER BY a.nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@d1", desde);
            cmd.Parameters.AddWithValue("@d2", hasta);
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        public async Task<DataTable> ReporteAsistenciasAsync(DateTime desde, DateTime hasta)
        {
            const string sql = @"
                SELECT a.codigo, a.nombre,
                       SUM(CASE WHEN ea.nombre = 'Presente' THEN 1 ELSE 0 END) AS presentes,
                       COUNT(*) AS total
                  FROM asistencias asis
                  INNER JOIN asignaturas a ON a.id = asis.asignatura_id
                  INNER JOIN estado_asistencia ea ON ea.id = asis.estado_id
                 WHERE asis.fecha BETWEEN @d1 AND @d2
              GROUP BY a.codigo, a.nombre
              ORDER BY a.nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@d1", desde);
            cmd.Parameters.AddWithValue("@d2", hasta);
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        public async Task<DataTable> ReporteCalificacionesGlobalAsync(DateTime desde, DateTime hasta)
        {
            const string sql = @"
                SELECT u.cedula, u.nombres, u.apellidos,
                       a.codigo, a.nombre AS asignatura,
                       AVG(c.nota) AS promedio
                  FROM calificaciones c
                  INNER JOIN usuarios u ON u.id = c.estudiante_id
                  INNER JOIN asignaturas a ON a.id = c.asignatura_id
                 WHERE c.fecha_registro BETWEEN @d1 AND @d2
              GROUP BY u.cedula, u.nombres, u.apellidos, a.codigo, a.nombre
              ORDER BY u.apellidos, u.nombres, a.nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@d1", desde);
            cmd.Parameters.AddWithValue("@d2", hasta);
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        // =========================== AUDITORÍA ====================
        public async Task<DataTable> AuditoriaAsync(string? usuarioTexto, string? accion, DateTime desde, DateTime hasta)
        {
            using var cn = await AbrirConexionAsync();

            bool hasUsuario = await ColumnaExisteAsync(cn, "auditoria", "usuario");
            bool hasUsuarioId = await ColumnaExisteAsync(cn, "auditoria", "usuario_id");

            string selectUsuario = hasUsuario
                ? "a.usuario"
                : hasUsuarioId
                    ? "COALESCE(u.cedula, u.correo) AS usuario"
                    : "CAST(NULL AS CHAR) AS usuario";

            string join = hasUsuarioId ? "LEFT JOIN usuarios u ON u.id = a.usuario_id" : "";

            string filtroUsuario = hasUsuario
                ? "(@usr IS NULL OR @usr='' OR a.usuario LIKE CONCAT('%',@usr,'%'))"
                : hasUsuarioId
                    ? "(@usr IS NULL OR @usr='' OR u.cedula LIKE CONCAT('%',@usr,'%') OR u.correo LIKE CONCAT('%',@usr,'%'))"
                    : "1=1";

            string sql = $@"
                SELECT a.id, {selectUsuario}, a.accion, a.descripcion, a.fecha
                  FROM auditoria a
                  {join}
                 WHERE {filtroUsuario}
                   AND (@acc IS NULL OR @acc='' OR a.accion = @acc)
                   AND a.fecha >= @d1 AND a.fecha < DATE_ADD(@d2, INTERVAL 1 DAY)
                 ORDER BY a.fecha DESC;";

            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@usr", usuarioTexto ?? "");
            cmd.Parameters.AddWithValue("@acc", accion ?? "");
            cmd.Parameters.AddWithValue("@d1", desde.Date);
            cmd.Parameters.AddWithValue("@d2", hasta.Date);

            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        public async Task<int> BackfillAuditoriaUsuariosAsync()
        {
            using var cn = await AbrirConexionAsync();

            bool hasUsuario = await ColumnaExisteAsync(cn, "auditoria", "usuario");
            bool hasUsuarioId = await ColumnaExisteAsync(cn, "auditoria", "usuario_id");

            string q;
            if (hasUsuarioId)
            {
                q = @"SELECT u.id, COALESCE(u.cedula, u.correo) AS clave
              FROM usuarios u
              WHERE NOT EXISTS (SELECT 1 FROM auditoria a WHERE a.usuario_id = u.id)";
            }
            else if (hasUsuario)
            {
                q = @"SELECT u.id, COALESCE(u.cedula, u.correo) AS clave
              FROM usuarios u
              WHERE NOT EXISTS (
                SELECT 1 FROM auditoria a
                WHERE a.usuario = u.cedula OR a.usuario = u.correo
              )";
            }
            else
            {
                return 0;
            }

            var faltantes = new List<(int id, string clave)>();
            using (var cmd = new MySqlCommand(q, cn))
            using (var rd = await cmd.ExecuteReaderAsync())
            {
                while (await rd.ReadAsync())
                    faltantes.Add((rd.GetInt32("id"), rd.GetString("clave")));
            }

            int insertados = 0;
            foreach (var u in faltantes)
            {
                if (hasUsuarioId && hasUsuario)
                    await LogAuditoriaAsync(cn, u.id, u.clave, "bootstrap_usuario", "Evento base de auditoría");
                else if (hasUsuarioId)
                    await LogAuditoriaAsync(cn, u.id, null, "bootstrap_usuario", "Evento base de auditoría");
                else
                    await LogAuditoriaAsync(cn, null, u.clave, "bootstrap_usuario", "Evento base de auditoría");

                insertados++;
            }
            return insertados;
        }

        // === AUDITORÍA (API pública para la UI) ===
        public async Task RegistrarAuditoriaAsync(int? actorId, string? usuarioTexto,
                                                  string accion, string descripcion)
        {
            using var cn = await AbrirConexionAsync();
            await LogAuditoriaAsync(cn, actorId, usuarioTexto, accion, descripcion);
        }

        // --- PRIVADO: inserta auditoría y la replica a Mongo ---
        private async Task LogAuditoriaAsync(MySqlConnection cn, int? actorId, string? usuarioTexto,
                                             string accion, string descripcion)
        {
            bool hasUsuario = await ColumnaExisteAsync(cn, "auditoria", "usuario");
            bool hasUsuarioId = await ColumnaExisteAsync(cn, "auditoria", "usuario_id");

            if (usuarioTexto == null && actorId.HasValue && hasUsuario)
            {
                using var q = new MySqlCommand(
                    "SELECT COALESCE(cedula, correo) FROM usuarios WHERE id=@id LIMIT 1;", cn);
                q.Parameters.AddWithValue("@id", actorId.Value);
                usuarioTexto = Convert.ToString(await q.ExecuteScalarAsync());
            }

            string sql;
            if (hasUsuario && hasUsuarioId)
            {
                sql = @"INSERT INTO auditoria (usuario_id, usuario, accion, descripcion, fecha)
                        VALUES (@uid, @usr, @acc, @des, NOW());";
            }
            else if (hasUsuario)
            {
                sql = @"INSERT INTO auditoria (usuario, accion, descripcion, fecha)
                        VALUES (@usr, @acc, @des, NOW());";
            }
            else if (hasUsuarioId)
            {
                sql = @"INSERT INTO auditoria (usuario_id, accion, descripcion, fecha)
                        VALUES (@uid, @acc, @des, NOW());";
            }
            else
            {
                sql = @"INSERT INTO auditoria (accion, descripcion, fecha)
                        VALUES (@acc, @des, NOW());";
            }

            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@uid", (object?)actorId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@usr", (object?)usuarioTexto ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@acc", accion);
            cmd.Parameters.AddWithValue("@des", descripcion);
            await cmd.ExecuteNonQueryAsync();

            await TryMongo(m => m.InsertAuditoriaAsync(DateTime.UtcNow, accion, descripcion, actorId, usuarioTexto));
        }

        public async Task<DataTable> GetAsistenciasResumenEstudianteAsync(int estudianteId)
        {
            const string sql = @"
        SELECT a.nombre AS Asignatura,
               SUM(CASE WHEN ea.nombre = 'Presente' THEN 1 ELSE 0 END) AS Presentes,
               COUNT(*) AS Total,
               ROUND(SUM(CASE WHEN ea.nombre = 'Presente' THEN 1 ELSE 0 END) * 100.0 / NULLIF(COUNT(*),0), 2) AS Porcentaje
          FROM asistencias asis
          JOIN asignaturas a   ON a.id = asis.asignatura_id
          JOIN estado_asistencia ea ON ea.id = asis.estado_id
         WHERE asis.estudiante_id = @e
      GROUP BY a.id, a.nombre
      ORDER BY a.nombre;";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@e", estudianteId);
            using var ad = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            ad.Fill(dt);
            return dt;
        }

        // ======================== FALLBACK / SYNC HELPERS ========================
        private async Task GuardarNotaSqlOnlyAsync(int estudianteId, int asignaturaId, int docenteId, int parcialId, decimal nota)
        {
            const string sql = @"INSERT INTO calificaciones (estudiante_id, asignatura_id, docente_id, parcial_id, nota)
                         VALUES (@e,@a,@d,@p,@n);";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@e", estudianteId);
            cmd.Parameters.AddWithValue("@a", asignaturaId);
            cmd.Parameters.AddWithValue("@d", docenteId);
            cmd.Parameters.AddWithValue("@p", parcialId);
            cmd.Parameters.AddWithValue("@n", nota);
            await cmd.ExecuteNonQueryAsync();
        }

        private async Task RegistrarAsistenciaSqlOnlyAsync(int estudianteId, int asignaturaId, int docenteId, DateTime fecha, int estadoId)
        {
            const string sql = @"INSERT INTO asistencias (estudiante_id, asignatura_id, docente_id, fecha, estado_id)
                         VALUES (@e,@a,@d,@f,@s);";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@e", estudianteId);
            cmd.Parameters.AddWithValue("@a", asignaturaId);
            cmd.Parameters.AddWithValue("@d", docenteId);
            cmd.Parameters.AddWithValue("@f", fecha.Date);
            cmd.Parameters.AddWithValue("@s", estadoId);
            await cmd.ExecuteNonQueryAsync();
        }

        private async Task AsignarTareaSqlOnlyAsync(int asignaturaId, int docenteId, string titulo, string descripcion, DateTime fechaEntrega)
        {
            const string sql = @"INSERT INTO tareas (asignatura_id, docente_id, titulo, descripcion, fecha_entrega)
                         VALUES (@a,@d,@t,@x,@f);";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@a", asignaturaId);
            cmd.Parameters.AddWithValue("@d", docenteId);
            cmd.Parameters.AddWithValue("@t", titulo);
            cmd.Parameters.AddWithValue("@x", descripcion);
            cmd.Parameters.AddWithValue("@f", fechaEntrega.Date);
            await cmd.ExecuteNonQueryAsync();
        }

        private async Task SubirCertificadoSqlOnlyAsync(int estudianteId, int tipoCertId, byte[] pdf)
        {
            const string sql = @"INSERT INTO certificados (estudiante_id, tipo_certificado_id, archivo, fecha_generado)
                         VALUES (@e,@t,@b,NOW());";
            using var cn = await AbrirConexionAsync();
            using var cmd = new MySqlCommand(sql, cn);
            cmd.Parameters.Add("@e", MySqlDbType.Int32).Value = estudianteId;
            cmd.Parameters.Add("@t", MySqlDbType.Int32).Value = tipoCertId;
            cmd.Parameters.Add("@b", MySqlDbType.LongBlob).Value = pdf;
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>
        /// Reprocesa la cola de Mongo → aplica operaciones pendientes a MySQL.
        /// Llama esto periódicamente desde Program.cs
        /// </summary>
        public async Task<int> ProcessPendingFromMongoAsync(int max = 100)
        {
            if (_mongo == null) return 0;

            var list = await _mongo.ListPendingAsync("sql", max);
            int ok = 0;

            foreach (var d in list)
            {
                var id = d["_id"].AsObjectId;
                var op = d["op"].AsString;
                var p = d["payload"].AsBsonDocument;

                try
                {
                    switch (op)
                    {
                        case "guardar_nota":
                            await GuardarNotaSqlOnlyAsync(
                                p["estudianteId"].AsInt32,
                                p["asignaturaId"].AsInt32,
                                p["docenteId"].AsInt32,
                                p["parcialId"].AsInt32,
                                (decimal)p["nota"].ToDouble());
                            break;

                        case "registrar_asistencia":
                            await RegistrarAsistenciaSqlOnlyAsync(
                                p["estudianteId"].AsInt32,
                                p["asignaturaId"].AsInt32,
                                p["docenteId"].AsInt32,
                                p["fecha"].ToUniversalTime(),
                                p["estadoId"].AsInt32);
                            break;

                        case "asignar_tarea":
                            await AsignarTareaSqlOnlyAsync(
                                p["asignaturaId"].AsInt32,
                                p["docenteId"].AsInt32,
                                p["titulo"].AsString,
                                p["descripcion"].AsString,
                                p["fechaEntrega"].ToUniversalTime());
                            break;

                        case "subir_certificado":
                            await SubirCertificadoSqlOnlyAsync(
                                p["estudianteId"].AsInt32,
                                p["tipoCertId"].AsInt32,
                                Convert.FromBase64String(p["pdfB64"].AsString));
                            break;

                        default:
                            await _mongo.IncrementRetryAsync(id, "op desconocida");
                            continue;
                    }

                    await _mongo.RemovePendingAsync(id);
                    ok++;
                }
                catch (Exception ex)
                {
                    await _mongo.IncrementRetryAsync(id, ex.Message);
                }
            }

            return ok;
        }

        // =============== LOGIN OFFLINE (usa el respaldo en Mongo) ===============
        public async Task<(int id, string nombre, int rolId, string rolNombre)?>
            LoginOfflineAsync(string usuario, string contraseña)
        {
            if (_mongo == null) return null;

            try
            {
                var found = await _mongo.FindUserForOfflineLoginAsync(usuario);
                if (found == null) return null;

                var (mysqlId, nombre, rolId, pwdSha) = found.Value;
                if (string.IsNullOrWhiteSpace(pwdSha)) return null;

                var entered = Sha256Upper(contraseña); // HEX en mayúsculas
                if (!string.Equals(pwdSha, entered, StringComparison.OrdinalIgnoreCase))
                    return null;

                string rolNombre = rolId switch
                {
                    1 => "Administrador",
                    2 => "Docente",
                    3 => "Estudiante",
                    _ => $"Rol {rolId}"
                };

                return (mysqlId, nombre, rolId, rolNombre);
            }
            catch
            {
                return null;
            }
        }
        public async Task<int> BackfillUsuariosToMongoAsync()
        {
            if (_mongo == null) return 0;

            using var cn = await AbrirConexionAsync();

            const string sql = @"
        SELECT id, cedula, nombres, apellidos, correo, rol_id AS rolId, estado AS activo, contraseña
        FROM usuarios;";

            using var cmd = new MySqlCommand(sql, cn);
            using var rd = await cmd.ExecuteReaderAsync();

            int n = 0;
            while (await rd.ReadAsync())
            {
                int id = rd.GetInt32("id");
                string cedula = rd["cedula"]?.ToString() ?? "";
                string nombres = rd["nombres"]?.ToString() ?? "";
                string apellidos = rd["apellidos"]?.ToString() ?? "";
                string correo = rd["correo"]?.ToString() ?? "";
                int rolId = Convert.ToInt32(rd["rolId"]);
                bool activo = rd["activo"] == DBNull.Value ? true : Convert.ToInt32(rd["activo"]) == 1;

                string? hash = rd["contraseña"]?.ToString();
                string? sha256 = null;

                // Guardamos solo si ya está en SHA-256 (64 hex). Si era MD5/PLAIN, se actualizará
                // automáticamente cuando ese usuario inicie sesión online.
                if (!string.IsNullOrEmpty(hash) && Regex.IsMatch(hash, "^[A-Fa-f0-9]{64}$"))
                    sha256 = hash.ToUpperInvariant();

                await _mongo.UpsertUsuarioAsync(id, cedula, nombres, apellidos, correo, rolId, activo,
                                                sha256, null, null);
                n++;
            }
            return n;
        }

        public Task<bool> PingMongoAsync() => _mongo?.PingAsync() ?? Task.FromResult(false);
    }
}
