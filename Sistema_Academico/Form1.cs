// Form1.cs
using System;
using System.Linq;
using System.Net.Mail;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using MySql.Data.MySqlClient;   // para capturar MySqlException

namespace Sistema_Academico
{
    public partial class Form1 : Form
    {
        private readonly MySqlAcademicService _svc;
        private readonly ErrorProvider _err = new ErrorProvider();

        // Navegación single-window
        private Panel? _panelHost;       // contenedor de pantallas embebidas
        private Form? _currentChild;     // pantalla actual
        private int _headerOriginalHeight = 0;

        public Form1()
        {
            InitializeComponent();

            _svc = Program.Svc ?? new MySqlAcademicService();

            // ErrorProvider
            _err.ContainerControl = this;
            _err.BlinkStyle = ErrorBlinkStyle.NeverBlink;

            // Eventos base
            Shown += Form1_Shown;
            Load += Form1_Load;
            Resize += Form1_Resize;
            chkMostrar.CheckedChanged += chkMostrar_CheckedChanged;
            btnIniciar.Click += btnIniciar_Click;

            // UI y host de navegación
            ConfigurarValidacionesUI();
            EnsureHostPanel();
        }

        // ================= Host single-window =================
        private void EnsureHostPanel()
        {
            var found = Controls.Find("panelHost", true).FirstOrDefault();
            if (found is Panel p) _panelHost = p;
            else
            {
                _panelHost = new Panel
                {
                    Name = "panelHost",
                    Dock = DockStyle.Fill,
                    BackColor = this.BackColor
                };
                Controls.Add(_panelHost);
                _panelHost.SendToBack();   // que quede detrás del panel de login
            }
        }

        public void NavigateTo(Form child)
        {
            if (_panelHost == null) return;

            HideHeaderForChild();
            panelCard.Visible = false;

            if (_currentChild != null)
            {
                try { _currentChild.Close(); } catch { }
                try { _currentChild.Dispose(); } catch { }
                _panelHost.Controls.Clear();
                _currentChild = null;
            }

            _currentChild = child;
            child.TopLevel = false;
            child.FormBorderStyle = FormBorderStyle.None;
            child.Dock = DockStyle.Fill;

            var lbl = child.Controls.Find("lblTitulo", true).FirstOrDefault() as Label;
            if (lbl != null) lbl.Visible = false;

            _panelHost.Controls.Add(child);
            child.Show();
            child.BringToFront();
        }

        public void NavigateToLogin()
        {
            if (_panelHost != null)
            {
                if (_currentChild != null)
                {
                    try { _currentChild.Close(); } catch { }
                    try { _currentChild.Dispose(); } catch { }
                    _panelHost.Controls.Clear();
                    _currentChild = null;
                }
            }

            ShowHeaderForLogin();
            panelCard.Visible = true;
            ClearLoginFields();
        }

        // ===================== Validaciones ====================
        private void ConfigurarValidacionesUI()
        {
            this.AcceptButton = btnIniciar;

            // Usuario (email, cédula, o ID legado numérico)
            txtUsuario.MaxLength = 254;
            txtUsuario.KeyPress += (s, e) =>
            {
                if (char.IsControl(e.KeyChar)) return;
                if (!(char.IsLetterOrDigit(e.KeyChar) || "@._-+".Contains(e.KeyChar)))
                    e.Handled = true;
            };
            txtUsuario.Leave += (s, e) =>
            {
                var u = (txtUsuario.Text ?? "").Trim();
                txtUsuario.Text = u;

                if (string.IsNullOrEmpty(u))
                {
                    _err.SetError(txtUsuario, "Ingresa tu email o tu cédula (10 dígitos).");
                    return;
                }

                if (EsEmail(u) || EsCedulaEcuador(u))
                    _err.SetError(txtUsuario, "");
                else if (EsUsuarioFormatoAntiguo(u))
                    _err.SetError(txtUsuario, "Formato antiguo (numérico). Intentaré iniciar sesión.");
                else
                    _err.SetError(txtUsuario, "Formato inválido. Usa email, cédula o tu ID antiguo.");
            };

            // Password
            txtContraseña.MaxLength = 128;
            txtContraseña.UseSystemPasswordChar = !chkMostrar.Checked;
            txtContraseña.Leave += (s, e) =>
            {
                var p = txtContraseña.Text ?? "";
                if (string.IsNullOrEmpty(p))
                    _err.SetError(txtContraseña, "Ingresa tu contraseña.");
                else if (p.Length < 4)
                    _err.SetError(txtContraseña, "Contraseña demasiado corta.");
                else
                    _err.SetError(txtContraseña, "");
            };
        }

        private static bool EsEmail(string email)
        {
            email = (email ?? "").Trim();
            try { var m = new MailAddress(email); return m.Address == email && email.Contains('@'); }
            catch { return false; }
        }

        private static bool EsCedulaEcuador(string cedula)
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

        private static bool EsUsuarioFormatoAntiguo(string usuarioLegado)
            => Regex.IsMatch(usuarioLegado ?? "", @"^\d{4,15}$");

        private bool ValidarLoginInputs()
        {
            bool ok = true;

            var usuario = (txtUsuario.Text ?? "").Trim();
            var pass = txtContraseña.Text ?? "";

            if (string.IsNullOrWhiteSpace(usuario))
            {
                _err.SetError(txtUsuario, "Ingresa tu email o cédula.");
                ok = false;
            }
            else if (EsEmail(usuario) || EsCedulaEcuador(usuario))
            {
                _err.SetError(txtUsuario, "");
            }
            else if (EsUsuarioFormatoAntiguo(usuario))
            {
                _err.SetError(txtUsuario, "Formato antiguo (numérico). Intentaré iniciar sesión.");
            }
            else
            {
                _err.SetError(txtUsuario, "Usuario inválido. Usa email, cédula o tu ID antiguo.");
            }

            if (string.IsNullOrWhiteSpace(pass))
            {
                _err.SetError(txtContraseña, "Ingresa tu contraseña.");
                ok = false;
            }
            else if (pass.Length < 4)
            {
                _err.SetError(txtContraseña, "Contraseña demasiado corta.");
                ok = false;
            }
            else
            {
                _err.SetError(txtContraseña, "");
            }

            return ok;
        }

        // =================== Auditoría inicial ===================
        private async void Form1_Shown(object? sender, EventArgs e)
        {
            try
            {
                _ = await _svc.PingMongoAsync();
                await _svc.RegistrarAuditoriaAsync(null, "ui", "abrir_login", "Formulario de login mostrado");
            }
            catch { /* best-effort */ }
        }

        private void Form1_Load(object? sender, EventArgs e)
        {
            txtContraseña.UseSystemPasswordChar = !chkMostrar.Checked;
            CenterCard();

            if (panelHeader != null && _headerOriginalHeight == 0)
                _headerOriginalHeight = panelHeader.Height;

            ShowHeaderForLogin();
        }

        private void Form1_Resize(object? sender, EventArgs e) => CenterCard();

        private void CenterCard()
        {
            panelCard.Left = Math.Max(0, (ClientSize.Width - panelCard.Width) / 2);
            panelCard.Top = Math.Max(0, (ClientSize.Height - panelCard.Height) / 2);
        }

        private void chkMostrar_CheckedChanged(object? sender, EventArgs e)
        {
            txtContraseña.UseSystemPasswordChar = !chkMostrar.Checked;
        }

        // ====================== Login ============================
        private async void btnIniciar_Click(object? sender, EventArgs e)
        {
            if (!ValidarLoginInputs()) return;

            var usuario = (txtUsuario.Text ?? "").Trim();
            var pass = txtContraseña.Text;

            btnIniciar.Enabled = false;
            Cursor = Cursors.WaitCursor;

            try
            {
                if (EsEmail(usuario)) usuario = usuario.ToLowerInvariant();

                // 1) Intento normal contra MySQL
                var login = await _svc.LoginWithMustChangeAsync(usuario, pass);
                if (login != null)
                {
                    Program.IsOffline = false;

                    var (userId, nombre, rolId, rolNombre, mustChange) = login.Value;
                    try { await _svc.RegistrarAuditoriaAsync(userId, null, "login", $"Ingreso correcto: {usuario}"); } catch { }

                    AbrirPanelPorRol(rolId, userId, nombre, rolNombre);
                    return;
                }

                MessageBox.Show("Usuario o contraseña incorrectos.", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (MySqlException) // 2) MySQL caído → login OFFLINE con Mongo
            {
                var off = await _svc.LoginOfflineAsync(usuario, pass);
                if (off != null)
                {
                    Program.IsOffline = true;

                    MessageBox.Show(
                        "MySQL está apagado. Entrarás en modo OFFLINE.\n" +
                        "Algunas funciones que dependen de SQL se deshabilitarán hasta que el servidor vuelva.",
                        "Modo OFFLINE",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);

                    try { await _svc.RegistrarAuditoriaAsync(off.Value.id, null, "login_offline", $"Ingreso offline: {usuario}"); } catch { }

                    AbrirPanelPorRol(off.Value.rolId, off.Value.id, off.Value.nombre, off.Value.rolNombre);
                    return;
                }

                MessageBox.Show(
                    "No se pudo conectar con MySQL y tampoco fue posible validar tus credenciales con el respaldo de Mongo.",
                    "Sin conexión",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo conectar con MySQL.\n" + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnIniciar.Enabled = true;
                Cursor = Cursors.Default;
            }
        }

        private void AbrirPanelPorRol(int rolId, int userId, string nombre, string? rolNombre)
        {
            string rolText = (rolNombre ?? "").Trim().ToLowerInvariant();

            Form pantalla = rolId switch
            {
                3 => new Administrador(userId, nombre),                               // Administrador
                2 => new Docente(userId, nombre),                                     // Docente
                1 => new Estudiante(userId, nombre),                                  // Estudiante
                _ when rolText.Contains("admin") => new Administrador(userId, nombre),
                _ when rolText.Contains("doc") => new Docente(userId, nombre),
                _ => new Estudiante(userId, nombre)
            };

            NavigateTo(pantalla);
        }

        // ================= Header / Login helpers ================
        private void ShowHeaderForLogin()
        {
            if (panelHeader == null) return;
            panelHeader.Visible = true;
            panelHeader.Height = _headerOriginalHeight > 0 ? _headerOriginalHeight : 48;
        }

        private void HideHeaderForChild()
        {
            if (panelHeader == null) return;
            panelHeader.Visible = false;
        }

        private void ClearLoginFields()
        {
            try { _err.Clear(); } catch { }

            txtUsuario.Text = string.Empty;
            txtContraseña.Text = string.Empty;

            chkMostrar.Checked = false;
            txtContraseña.UseSystemPasswordChar = true;

            txtUsuario.Focus();
        }

        private void panelHeader_Paint(object? sender, PaintEventArgs e) { }
    }
}
