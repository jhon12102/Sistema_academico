using System;
using System.Collections.Generic;
using System.Data;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Sistema_Academico
{
    public class Usuarios  {
        public int Revisados { get; set; }
        public int Normalizados { get; set; }
        public int Deshabilitados { get; set; }
        public List<string> Invalidos { get; } = new();
    }

    public static class UsuariosBackfill
    {
        /// <param name="svc">Tu servicio MySQL</param>
        /// <param name="actorId">Opcional para auditoría</param>
        /// <param name="guardarCambios">Si false, solo simula</param>
        /// <param name="deshabilitarInvalidos">Si true, pone estado=0 a inválidos</param>
        public static async Task<Usuarios> EjecutarAsync(
            MySqlAcademicService svc,
            int? actorId = null,
            bool guardarCambios = true,
            bool deshabilitarInvalidos = false)
        {
            var res = new Usuarios();

            DataTable dt = await svc.BuscarUsuariosAsync(null); // trae todos
            foreach (DataRow r in dt.Rows)
            {
                res.Revisados++;

                int id = Convert.ToInt32(r["id"]);
                string cedula = r["cedula"]?.ToString() ?? "";
                string nombres = r["nombres"]?.ToString() ?? "";
                string apellidos = r["apellidos"]?.ToString() ?? "";
                string correo = r["correo"]?.ToString() ?? "";
                int rolId = Convert.ToInt32(r["rol_id"]);
                bool estado = Convert.ToInt32(r["estado"]) == 1;

                var (nNom, nApe, nMail) = ValidacionesUsuarios.NormalizaCampos(nombres, apellidos, correo);

                bool valido =
                    Regex.IsMatch(cedula, @"^\d{10}$") &&
                    ValidacionesUsuarios.CedulaEcuadorValida(cedula) &&
                    nNom.Length >= 3 && ValidacionesUsuarios.SoloLetrasEspaciosGuiones(nNom) &&
                    nApe.Length >= 3 && ValidacionesUsuarios.SoloLetrasEspaciosGuiones(nApe) &&
                    ValidacionesUsuarios.EmailValido(nMail);

                if (!valido)
                {
                    res.Invalidos.Add($"ID {id} – céd:{cedula} – nom:'{nNom}' – ape:'{nApe}' – mail:'{nMail}'");
                    if (deshabilitarInvalidos && estado && guardarCambios)
                    {
                        await svc.UpdateUsuarioAsync(id, cedula, nNom, nApe, nMail, rolId, false);
                        if (actorId != null)
                            await svc.RegistrarAuditoriaAsync(actorId.Value, null, "deshabilitar_usuario_datos_invalidos", $"ID {id}");
                        res.Deshabilitados++;
                    }
                    continue;
                }

                // Normalización “idempotente”
                if (nNom != nombres || nApe != apellidos || nMail != correo)
                {
                    if (guardarCambios)
                    {
                        await svc.UpdateUsuarioAsync(id, cedula, nNom, nApe, nMail, rolId, estado);
                        if (actorId != null)
                            await svc.RegistrarAuditoriaAsync(actorId.Value, null, "normalizar_usuario", $"ID {id}");
                    }
                    res.Normalizados++;
                }
            }
            return res;
        }
    }
}
