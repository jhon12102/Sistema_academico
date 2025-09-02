using System;
using System.Net.Mail;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Sistema_Academico
{
    /// <summary>
    /// Reglas y utilidades de validación reutilizables para todos los formularios.
    /// </summary>
    public static class Validaciones
    {
        // ====== Reglas puras (sin UI) ======

        public static bool IsDigits(string s, int exactCount)
            => Regex.IsMatch(s ?? "", @"^\d{" + exactCount + "}$");

        public static bool IsEcuadorCedula(string cedula)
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

        public static bool IsName(string s)
            => Regex.IsMatch(s ?? "", @"^[\p{L} \-']{3,}$"); // mínimo 3, letras/espacios/guion/apóstrofe

        public static string NormalizeSpaces(string s)
            => Regex.Replace((s ?? "").Trim(), @"\s{2,}", " ");

        public static bool IsEmail(string email)
        {
            email = (email ?? "").Trim();
            try
            {
                var m = new MailAddress(email);
                return m.Address == email && email.Contains('@');
            }
            catch { return false; }
        }

        // ====== Helpers de UI (para no repetir en cada form) ======

        /// <summary>
        /// Configura MaxLength, filtros de teclado y normalización para los TextBox de usuario.
        /// Llama una sola vez (por ejemplo, en el constructor del form).
        /// </summary>
        public static void WireUserInputs(TextBox txtCedula, TextBox txtNombres, TextBox txtApellidos, TextBox txtCorreo)
        {
            // Longitudes
            txtCedula.MaxLength = 10;
            txtNombres.MaxLength = 60;
            txtApellidos.MaxLength = 60;
            txtCorreo.MaxLength = 254;

            // Filtros de teclado
            txtCedula.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };

            KeyPressEventHandler soloLetrasEspacios = (s, e) =>
            {
                if (!(char.IsControl(e.KeyChar) || char.IsLetter(e.KeyChar) || e.KeyChar == ' ' || e.KeyChar == '-' || e.KeyChar == '\''))
                    e.Handled = true;
            };
            txtNombres.KeyPress += soloLetrasEspacios;
            txtApellidos.KeyPress += soloLetrasEspacios;

            // Normalización al salir
            txtNombres.Leave += (s, e) => txtNombres.Text = NormalizeSpaces(txtNombres.Text);
            txtApellidos.Leave += (s, e) => txtApellidos.Text = NormalizeSpaces(txtApellidos.Text);
            txtCorreo.Leave += (s, e) => txtCorreo.Text = (txtCorreo.Text ?? "").Trim().ToLowerInvariant();
        }

        public static void ClearErrors(ErrorProvider err,
            Control? cedula = null, Control? nombres = null, Control? apellidos = null, Control? correo = null, Control? rol = null)
        {
            if (cedula != null) err.SetError(cedula, "");
            if (nombres != null) err.SetError(nombres, "");
            if (apellidos != null) err.SetError(apellidos, "");
            if (correo != null) err.SetError(correo, "");
            if (rol != null) err.SetError(rol, "");
        }

        /// <summary>
        /// Valida un formulario con campos de Usuario (cédula, nombres, apellidos, correo y rol).
        /// Devuelve true si es válido y deja los mensajes en ErrorProvider / lblStatus.
        /// </summary>
        public static bool ValidateUserForm(
            ErrorProvider err, Label lblStatus,
            TextBox txtCedula, TextBox txtNombres, TextBox txtApellidos, TextBox txtCorreo, ComboBox cbRol)
        {
            ClearErrors(err, txtCedula, txtNombres, txtApellidos, txtCorreo, cbRol);

            string ced = (txtCedula.Text ?? "").Trim();
            string nom = NormalizeSpaces(txtNombres.Text);
            string ape = NormalizeSpaces(txtApellidos.Text);
            string mail = (txtCorreo.Text ?? "").Trim();

            if (!IsDigits(ced, 10))
            {
                err.SetError(txtCedula, "La cédula debe tener exactamente 10 dígitos.");
                lblStatus.Text = "Error: cédula inválida (10 dígitos).";
                return false;
            }
            if (!IsEcuadorCedula(ced))
            {
                err.SetError(txtCedula, "Cédula no válida según algoritmo ecuatoriano.");
                lblStatus.Text = "Error: cédula no supera validación.";
                return false;
            }

            if (!IsName(nom))
            {
                err.SetError(txtNombres, "Mínimo 3 letras. Solo letras/espacios (guion y ' permitidos).");
                lblStatus.Text = "Error en nombres.";
                return false;
            }
            if (!IsName(ape))
            {
                err.SetError(txtApellidos, "Mínimo 3 letras. Solo letras/espacios (guion y ' permitidos).");
                lblStatus.Text = "Error en apellidos.";
                return false;
            }
            if (!IsEmail(mail))
            {
                err.SetError(txtCorreo, "Correo no válido.");
                lblStatus.Text = "Error en correo.";
                return false;
            }
            if (cbRol.SelectedItem is null)
            {
                err.SetError(cbRol, "Selecciona un rol.");
                lblStatus.Text = "Error: selecciona un rol.";
                return false;
            }

            // Normaliza back al control
            txtNombres.Text = nom;
            txtApellidos.Text = ape;
            txtCorreo.Text = mail.ToLowerInvariant();
            return true;
        }

        /// <summary>
        /// Valida un formulario de Asignaturas (código y nombre).
        /// </summary>
        public static bool ValidateAsignaturaForm(
            ErrorProvider err, Label lblStatus,
            TextBox txtCodigo, TextBox txtNombre, TextBox? txtDescripcion = null)
        {
            ClearErrors(err, txtCodigo, txtNombre, txtDescripcion);

            string cod = (txtCodigo.Text ?? "").Trim();
            string nom = NormalizeSpaces(txtNombre.Text);

            if (!Regex.IsMatch(cod, @"^[A-Za-z0-9\-_]{2,20}$"))
            {
                err.SetError(txtCodigo, "Código: 2–20 caracteres alfanuméricos (se permiten - y _).");
                lblStatus.Text = "Error en código de asignatura.";
                return false;
            }
            if (!Regex.IsMatch(nom, @"^[\p{L}0-9 .,\-']{3,}$"))
            {
                err.SetError(txtNombre, "Nombre: mínimo 3 caracteres (letras/números/espacios).");
                lblStatus.Text = "Error en nombre de asignatura.";
                return false;
            }
            if (txtDescripcion != null)
                txtDescripcion.Text = NormalizeSpaces(txtDescripcion.Text);

            txtCodigo.Text = cod;
            txtNombre.Text = nom;
            return true;
        }
    }
}
