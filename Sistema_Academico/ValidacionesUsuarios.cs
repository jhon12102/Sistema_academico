using System;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Sistema_Academico
{
    public static class ValidacionesUsuarios
    {
        public static string NormalizaEspacios(string s)
            => Regex.Replace((s ?? "").Trim(), @"\s{2,}", " ");

        public static bool EmailValido(string email)
        {
            email = (email ?? "").Trim();
            try
            {
                var m = new MailAddress(email);
                return m.Address == email && email.Contains('@');
            }
            catch { return false; }
        }

        public static bool SoloLetrasEspaciosGuiones(string s)
            => Regex.IsMatch(s ?? "", @"^[\p{L} \-']+$");

        public static bool CedulaEcuadorValida(string cedula)
        {
            if (!Regex.IsMatch(cedula ?? "", @"^\d{10}$")) return false;

            int provincia = int.Parse(cedula.Substring(0, 2));
            if (provincia < 1 || provincia > 24) return false;

            int tercer = cedula[2] - '0';
            if (tercer >= 6) return false;

            int[] coef = { 2, 1, 2, 1, 2, 1, 2, 1, 2 };
            int suma = 0;
            for (int i = 0; i < 9; i++)
            {
                int d = cedula[i] - '0';
                int prod = d * coef[i];
                if (prod >= 10) prod -= 9;
                suma += prod;
            }
            int decena = ((suma + 9) / 10) * 10;
            int verificador = decena - suma;
            if (verificador == 10) verificador = 0;
            return verificador == (cedula[9] - '0');
        }

        public static void ValidarOExplotar(string cedula, string nombres, string apellidos, string correo)
        {
            string nom = NormalizaEspacios(nombres);
            string ape = NormalizaEspacios(apellidos);
            string mail = (correo ?? "").Trim().ToLowerInvariant();

            if (!Regex.IsMatch(cedula ?? "", @"^\d{10}$"))
                throw new ArgumentException("La cédula debe tener exactamente 10 dígitos.");
            if (!CedulaEcuadorValida(cedula))
                throw new ArgumentException("Cédula no válida según algoritmo ecuatoriano.");

            if (nom.Length < 3 || !SoloLetrasEspaciosGuiones(nom))
                throw new ArgumentException("Nombres inválidos: mínimo 3 letras. Solo letras/espacios (guion y ' permitidos).");
            if (ape.Length < 3 || !SoloLetrasEspaciosGuiones(ape))
                throw new ArgumentException("Apellidos inválidos: mínimo 3 letras. Solo letras/espacios (guion y ' permitidos).");

            if (!EmailValido(mail))
                throw new ArgumentException("Correo no válido.");
        }

        public static (string nombres, string apellidos, string correo) NormalizaCampos(string nombres, string apellidos, string correo)
        {
            return (NormalizaEspacios(nombres),
                    NormalizaEspacios(apellidos),
                    (correo ?? "").Trim().ToLowerInvariant());
        }
    }
}
