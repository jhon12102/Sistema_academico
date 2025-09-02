using System;
using System.Data;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Net.Mail;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;

namespace Sistema_Academico
{
    public partial class Administrador : Form
    {
        private readonly MySqlAcademicService _svc;
        private readonly int _userId;
        private readonly string _nombre;

        // === Validación UI ===
        private readonly ErrorProvider _err = new ErrorProvider();

        public Administrador(int userId, string nombre)
        {
            InitializeComponent();

            // ErrorProvider
            _err.ContainerControl = this;
            _err.BlinkStyle = ErrorBlinkStyle.NeverBlink;

            // Reenlace de eventos (evitar duplicados)
            ReenlazarEventosUsuarios();
            ReenlazarEventosAsignaturas();
            ReenlazarEventosReportes();
            ReenlazarEventosAuditoria();

            // Configuración de longitudes y filtros de entrada
            ConfigurarValidacionesUI();
            ConfigurarValidacionesAsignaturaUI();

            _svc = new MySqlAcademicService();
            _userId = userId;
            _nombre = nombre;

            Text = string.IsNullOrWhiteSpace(_nombre) ? "Administrador" : $"Administrador – {_nombre}";
            var lbl = Controls.Find("lblStatus", true);
            if (lbl.Length > 0 && lbl[0] is Label l)
                l.Text = $"Sesión: {_nombre} (ID: {_userId})";

            this.Load += Administrador_Load;
        }

        public Administrador() : this(0, "Administrador") { }

        // ================== Load ==================
        private async void Administrador_Load(object? sender, EventArgs e)
        {
            try
            {
                await CargarCombos();
                dtDesde.Value = DateTime.Today.AddMonths(-1);
                dtHasta.Value = DateTime.Today;
                dtAudDesde.Value = DateTime.Today.AddMonths(-1);
                dtAudHasta.Value = DateTime.Today;

                // Saludo dinámico en el encabezado
                ActualizarSaludoEncabezado();

                await CargarUsuarios();
                await CargarAsignaturas();
                await CargarAccionesAsync();   // llena cbAccion con “Todas” + acciones BD

                try
                {
                    bool mongoOk = await _svc.PingMongoAsync();
                    lblStatus.Text = mongoOk ? "Mongo conectado" : "Mongo no configurado";
                }
                catch { /* no crítico */ }
                await FiltrarAuditoriaAsync(); // primer filtrado
                lblStatus.Text = "Listo";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al iniciar: " + ex.Message);
            }

            // Opcional: backfill de auditoría para usuarios antiguos
            try
            {
                int creados = await _svc.BackfillAuditoriaUsuariosAsync();
                if (creados > 0) lblStatus.Text = $"Auditoría inicial creada para {creados} usuarios.";
            }
            catch { /* no crítico */ }

            // ... dentro de Administrador_Load, al final del try principal:
            try
            {
                var bf = await UsuariosBackfill.EjecutarAsync(_svc, actorId: _userId, guardarCambios: true, deshabilitarInvalidos: false);
                if (bf.Normalizados > 0 || bf.Deshabilitados > 0)
                    lblStatus.Text = $"Backfill usuarios: {bf.Normalizados} normalizados, {bf.Deshabilitados} deshabilitados.";
                // MessageBox.Show(string.Join(Environment.NewLine, bf.Invalidos.Take(50)), "Usuarios inválidos (muestra)");
            }
            catch { /* best-effort */ }
        }

        // ================== DTO para combos ==================
        private class Rol
        {
            public int Id { get; set; }
            public string Nombre { get; set; } = "";
            public override string ToString() => Nombre;
        }

        // ================== Métodos de enlace de eventos ==================
        private void ReenlazarEventosUsuarios()
        {
            btnUsrNuevo.Click -= BtnUsrNuevo_Click;
            btnUsrNuevo.Click += BtnUsrNuevo_Click;

            btnUsrGuardar.Click -= btnUsrGuardar_Click;
            btnUsrGuardar.Click += btnUsrGuardar_Click;

            btnUsrActualizar.Click -= btnUsrActualizar_Click;
            btnUsrActualizar.Click += btnUsrActualizar_Click;

            btnUsrEliminar.Click -= btnUsrEliminar_Click;
            btnUsrEliminar.Click += btnUsrEliminar_Click;

            dgvUsuarios.CellClick -= dgvUsuarios_CellClick;
            dgvUsuarios.CellClick += dgvUsuarios_CellClick;

            btnBuscarUsuario.Click -= btnBuscarUsuario_Click;
            btnBuscarUsuario.Click += btnBuscarUsuario_Click;
        }

        private void ReenlazarEventosAsignaturas()
        {
            btnAsigNuevo.Click -= BtnAsigNuevo_Click;
            btnAsigNuevo.Click += BtnAsigNuevo_Click;

            btnAsigGuardar.Click -= btnAsigGuardar_Click;
            btnAsigGuardar.Click += btnAsigGuardar_Click;

            btnAsigActualizar.Click -= btnAsigActualizar_Click;
            btnAsigActualizar.Click += btnAsigActualizar_Click;

            btnAsigEliminar.Click -= btnAsigEliminar_Click;
            btnAsigEliminar.Click += btnAsigEliminar_Click;

            dgvAsignaturas.CellClick -= dgvAsignaturas_CellClick;
            dgvAsignaturas.CellClick += dgvAsignaturas_CellClick;

            btnBuscarAsig.Click -= btnBuscarAsig_Click;
            btnBuscarAsig.Click += btnBuscarAsig_Click;
        }

        private void ReenlazarEventosReportes()
        {
            btnGenerarReporte.Click -= btnGenerarReporte_Click;
            btnGenerarReporte.Click += btnGenerarReporte_Click;

            btnExportarReporte.Click -= btnExportarReporte_Click;
            btnExportarReporte.Click += btnExportarReporte_Click;
        }

        private void ReenlazarEventosAuditoria()
        {
            var btnFiltrarReal = this.Controls.Find("btnFiltrarAud", true).FirstOrDefault()
                              ?? this.Controls.Find("btnFiltrar", true).FirstOrDefault();

            if (btnFiltrarReal is Button b)
            {
                b.Click -= BtnFiltrarAud_Click;
                b.Click += BtnFiltrarAud_Click;
            }

            btnExportAud.Click -= btnExportAud_Click;
            btnExportAud.Click += btnExportAud_Click;

            txtFiltroUsuario.KeyDown -= TxtFiltroUsuario_KeyDown;
            txtFiltroUsuario.KeyDown += TxtFiltroUsuario_KeyDown;
        }

        // Handlers auxiliares
        private void BtnUsrNuevo_Click(object? sender, EventArgs e) => LimpiarUsuario();
        private void BtnAsigNuevo_Click(object? sender, EventArgs e) => LimpiarAsignatura();
        private async void BtnFiltrarAud_Click(object? sender, EventArgs e) => await FiltrarAuditoriaAsync();
        private async void TxtFiltroUsuario_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await FiltrarAuditoriaAsync();
            }
        }

        // ================== Métodos de carga inicial ==================
        private async Task CargarCombos()
        {
            try
            {
                var rolesTupla = await _svc.GetRolesAsync();
                var roles = rolesTupla.ConvertAll(r => new Rol { Id = r.Item1, Nombre = r.Item2 });

                cbRol.DataSource = roles;
                cbRol.DisplayMember = "Nombre";
                cbRol.ValueMember = "Id";

                if (cbAccion.Items.Count > 0) cbAccion.SelectedIndex = 0; // “Todas”
                if (cbTipoReporte.Items.Count > 0) cbTipoReporte.SelectedIndex = 0;
            }
            catch
            {
                cbRol.DataSource = new List<Rol> { new Rol { Id = 1, Nombre = "Administrador" } };
            }
        }

        // ================== Utilidad para detectar duplicados ==================
        private static bool EsDuplicado(Exception ex)
        {
            if (ex.Message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase)) return true;
            return ex.InnerException != null && EsDuplicado(ex.InnerException);
        }

        // ================== VALIDACIONES UI ==================
        private void ConfigurarValidacionesUI()
        {
            // Longitudes
            txtCedula.MaxLength = 10;
            txtNombres.MaxLength = 60;
            txtApellidos.MaxLength = 60;
            txtCorreo.MaxLength = 254;

            // Cédula: solo dígitos
            txtCedula.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };

            // Nombres/Apellidos: letras, espacios, guion y apóstrofe
            KeyPressEventHandler soloLetrasEspacios = (s, e) =>
            {
                if (!(char.IsControl(e.KeyChar) || char.IsLetter(e.KeyChar) || e.KeyChar == ' ' || e.KeyChar == '-' || e.KeyChar == '\''))
                    e.Handled = true;
            };
            txtNombres.KeyPress += soloLetrasEspacios;
            txtApellidos.KeyPress += soloLetrasEspacios;

            // Normalizaciones al salir
            txtNombres.Leave += (s, e) => txtNombres.Text = NormalizaEspacios(txtNombres.Text);
            txtApellidos.Leave += (s, e) => txtApellidos.Text = NormalizaEspacios(txtApellidos.Text);
            txtCorreo.Leave += (s, e) => txtCorreo.Text = (txtCorreo.Text ?? "").Trim().ToLowerInvariant();
        }

        // === Validaciones UI para Asignaturas ===
        private void ConfigurarValidacionesAsignaturaUI()
        {
            txtCodigo.MaxLength = 20;
            txtNombreAsig.MaxLength = 100;
            txtDescripcion.MaxLength = 500;

            // Código: solo letras, números, - y _
            txtCodigo.KeyPress += (s, e) =>
            {
                if (char.IsControl(e.KeyChar)) return;
                if (!(char.IsLetterOrDigit(e.KeyChar) || e.KeyChar == '-' || e.KeyChar == '_'))
                    e.Handled = true;
            };

            // Normaliza textos largos
            txtNombreAsig.Leave += (s, e) => txtNombreAsig.Text = NormalizaEspacios(txtNombreAsig.Text);
            txtDescripcion.Leave += (s, e) => txtDescripcion.Text = NormalizaEspacios(txtDescripcion.Text);
        }

        private void ClearErrors()
        {
            _err.SetError(txtCedula, "");
            _err.SetError(txtNombres, "");
            _err.SetError(txtApellidos, "");
            _err.SetError(txtCorreo, "");
            _err.SetError(cbRol, "");

            _err.SetError(txtCodigo, "");
            _err.SetError(txtNombreAsig, "");
            _err.SetError(txtDescripcion, "");
        }

        private static string NormalizaEspacios(string s)
        {
            s = (s ?? "").Trim();
            return Regex.Replace(s, @"\s{2,}", " ");
        }

        private static bool SoloLetrasEspaciosGuiones(string s)
        {
            // Letras (incluye acentos), espacios, guion y apóstrofe
            return Regex.IsMatch(s ?? "", @"^[\p{L} \-']+$");
        }

        private static bool EmailValido(string email)
        {
            email = (email ?? "").Trim();
            try
            {
                var m = new MailAddress(email);
                return m.Address == email && email.Contains('@');
            }
            catch { return false; }
        }

        /// <summary>
        /// Valida el formulario de usuario (cédula: 10 dígitos).
        /// </summary>
        private bool ValidarUsuarioForm()
        {
            ClearErrors();

            string ced = (txtCedula.Text ?? "").Trim();
            string nom = NormalizaEspacios(txtNombres.Text);
            string ape = NormalizaEspacios(txtApellidos.Text);
            string mail = (txtCorreo.Text ?? "").Trim();

            // Cédula: exactamente 10 dígitos
            if (!Regex.IsMatch(ced, @"^\d{10}$"))
            {
                _err.SetError(txtCedula, "La cédula debe tener exactamente 10 dígitos (solo números).");
                lblStatus.Text = "Error: cédula inválida (10 dígitos).";
                return false;
            }

            // Nombres
            if (nom.Length < 3 || !SoloLetrasEspaciosGuiones(nom))
            {
                _err.SetError(txtNombres, "Mínimo 3 letras. Solo letras/espacios (guion y ' permitidos).");
                lblStatus.Text = "Error en nombres.";
                return false;
            }

            // Apellidos
            if (ape.Length < 3 || !SoloLetrasEspaciosGuiones(ape))
            {
                _err.SetError(txtApellidos, "Mínimo 3 letras. Solo letras/espacios (guion y ' permitidos).");
                lblStatus.Text = "Error en apellidos.";
                return false;
            }

            // Correo
            if (!EmailValido(mail))
            {
                _err.SetError(txtCorreo, "Correo no válido.");
                lblStatus.Text = "Error en correo.";
                return false;
            }

            // Rol
            if (cbRol.SelectedItem is null)
            {
                _err.SetError(cbRol, "Selecciona un rol.");
                lblStatus.Text = "Error: selecciona un rol.";
                return false;
            }

            // Normaliza
            txtNombres.Text = nom;
            txtApellidos.Text = ape;
            txtCorreo.Text = mail.ToLowerInvariant();
            return true;
        }

        /// <summary>
        /// Valida formulario de Asignatura (código/nombre/desc).
        /// </summary>
        private bool ValidarAsignaturaForm()
        {
            _err.SetError(txtCodigo, "");
            _err.SetError(txtNombreAsig, "");
            _err.SetError(txtDescripcion, "");

            string cod = (txtCodigo.Text ?? "").Trim();
            string nom = NormalizaEspacios(txtNombreAsig.Text);
            string des = NormalizaEspacios(txtDescripcion.Text);

            if (!Regex.IsMatch(cod, @"^[A-Za-z0-9\-_]{2,20}$"))
            {
                _err.SetError(txtCodigo, "Código: 2–20 caracteres alfanuméricos (se permiten - y _).");
                lblStatus.Text = "Error en código de asignatura.";
                return false;
            }

            if (!Regex.IsMatch(nom, @"^[\p{L}0-9 .,\-']{3,}$"))
            {
                _err.SetError(txtNombreAsig, "Nombre: mínimo 3 caracteres (letras/números/espacios).");
                lblStatus.Text = "Error en nombre de asignatura.";
                return false;
            }

            txtCodigo.Text = cod;
            txtNombreAsig.Text = nom;
            txtDescripcion.Text = des;
            return true;
        }

        private bool ValidarRangoFechas(DateTime desde, DateTime hasta, string contexto)
        {
            if (desde > hasta)
            {
                MessageBox.Show($"El rango de fechas es inválido en {contexto}: 'Desde' no puede ser mayor que 'Hasta'.",
                                "Rango inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        // ================== USUARIOS ==================
        private async Task CargarUsuarios(string? filtro = null)
        {
            dgvUsuarios.DataSource = await _svc.BuscarUsuariosAsync(filtro);
        }

        private void LimpiarUsuario()
        {
            ClearErrors();
            txtCedula.Clear();
            txtNombres.Clear();
            txtApellidos.Clear();
            txtCorreo.Clear();
            if (cbRol.Items.Count > 0) cbRol.SelectedIndex = 0;
            chkEstadoUsuario.Checked = true;
            dgvUsuarios.ClearSelection();
            lblStatus.Text = "Formulario de usuario listo.";
        }

        private async void btnBuscarUsuario_Click(object sender, EventArgs e)
            => await CargarUsuarios(txtBuscarUsuario.Text.Trim());

        private void dgvUsuarios_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var row = dgvUsuarios.Rows[e.RowIndex];
            txtCedula.Text = row.Cells["cedula"].Value?.ToString() ?? "";
            txtNombres.Text = row.Cells["nombres"].Value?.ToString() ?? "";
            txtApellidos.Text = row.Cells["apellidos"].Value?.ToString() ?? "";
            txtCorreo.Text = row.Cells["correo"].Value?.ToString() ?? "";
            chkEstadoUsuario.Checked = Convert.ToInt32(row.Cells["estado"].Value) == 1;

            int rolId = Convert.ToInt32(row.Cells["rol_id"].Value);
            for (int i = 0; i < cbRol.Items.Count; i++)
                if ((cbRol.Items[i] as Rol)?.Id == rolId)
                    cbRol.SelectedIndex = i;

            ClearErrors();
        }

        private async void btnUsrGuardar_Click(object sender, EventArgs e)
        {
            try
            {
                if (!ValidarUsuarioForm()) return;

                if (cbRol.SelectedItem is not Rol rolSel)
                { MessageBox.Show("Selecciona un rol válido."); return; }

                var (id, tempPass) = await _svc.InsertUsuarioConTempAsync(
                    txtCedula.Text.Trim(),
                    txtNombres.Text.Trim(),
                    txtApellidos.Text.Trim(),
                    txtCorreo.Text.Trim(),
                    rolSel.Id,
                    chkEstadoUsuario.Checked
                );
                await CargarUsuarios(txtBuscarUsuario.Text.Trim());
                lblStatus.Text = $"Usuario creado (ID {id}).";

                await _svc.RegistrarAuditoriaAsync(_userId, null, "crear_usuario",
                    $"Creó usuario {txtCedula.Text.Trim()} ({txtNombres.Text.Trim()} {txtApellidos.Text.Trim()})");

                MessageBox.Show($"La contraseña temporal del usuario es:\n\n{tempPass}\n\nEl usuario deberá cambiarla al ingresar por primera vez.",
                    "Contraseña generada", MessageBoxButtons.OK, MessageBoxIcon.Information);

                bool esDocente = EsRolDocente(rolSel);
                bool esEstudiante = EsRolEstudiante(rolSel);

                if (esDocente || esEstudiante)
                {
                    var resp = MessageBox.Show(
                        $"¿Quieres asignar materias al {(esDocente ? "docente" : "estudiante")} recién creado?",
                        "Asignar materias", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (resp == DialogResult.Yes)
                    {
                        using var dlg = new AsignarMaterias(_svc, id, esDocente, _userId, _nombre);
                        dlg.ShowDialog(this);
                        lblStatus.Text = "Asignación de materias completada.";
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(EsDuplicado(ex) ? "El usuario ya existe." : "No se pudo guardar: " + ex.Message);
            }
        }

        private async void btnUsrActualizar_Click(object sender, EventArgs e)
        {
            try
            {
                if (dgvUsuarios.CurrentRow == null)
                { MessageBox.Show("Selecciona un usuario."); return; }

                if (!ValidarUsuarioForm()) return;

                if (cbRol.SelectedItem is not Rol rolSel)
                { MessageBox.Show("Selecciona un rol válido."); return; }

                int id = Convert.ToInt32(dgvUsuarios.CurrentRow.Cells["id"].Value);
                await _svc.UpdateUsuarioAsync(
                    id,
                    txtCedula.Text.Trim(),
                    txtNombres.Text.Trim(),
                    txtApellidos.Text.Trim(),
                    txtCorreo.Text.Trim(),
                    rolSel.Id,
                    chkEstadoUsuario.Checked
                );

                await CargarUsuarios(txtBuscarUsuario.Text.Trim());
                lblStatus.Text = $"Usuario actualizado (ID {id}).";

                await _svc.RegistrarAuditoriaAsync(_userId, null, "actualizar_usuario",
                    $"Actualizó usuario {txtCedula.Text.Trim()}");
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo actualizar: " + ex.Message);
            }
        }

        private async void btnUsrEliminar_Click(object sender, EventArgs e)
        {
            if (dgvUsuarios.CurrentRow == null) { MessageBox.Show("Selecciona un usuario."); return; }
            int id = Convert.ToInt32(dgvUsuarios.CurrentRow.Cells["id"].Value);
            if (MessageBox.Show($"¿Eliminar usuario {id}?", "Confirmar", MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            try
            {
                await _svc.DeleteUsuarioAsync(id);
                await CargarUsuarios(txtBuscarUsuario.Text.Trim());
                lblStatus.Text = $"Usuario eliminado (ID {id}).";

                await _svc.RegistrarAuditoriaAsync(_userId, null, "eliminar_usuario", $"Eliminó usuario ID {id}");
                LimpiarUsuario();
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo eliminar: " + ex.Message);
            }
        }

        // ================== ASIGNATURAS ==================
        private async Task CargarAsignaturas(string? filtro = null)
        {
            dgvAsignaturas.DataSource = await _svc.BuscarAsignaturasAsync(filtro);
        }

        private void LimpiarAsignatura()
        {
            _err.SetError(txtCodigo, "");
            _err.SetError(txtNombreAsig, "");
            _err.SetError(txtDescripcion, "");

            txtCodigo.Clear();
            txtNombreAsig.Clear();
            txtDescripcion.Clear();
            chkEstadoAsig.Checked = true;
            dgvAsignaturas.ClearSelection();
            lblStatus.Text = "Formulario de asignatura listo.";
        }

        private async void btnBuscarAsig_Click(object sender, EventArgs e)
            => await CargarAsignaturas(txtBuscarAsig.Text.Trim());

        private void dgvAsignaturas_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var row = dgvAsignaturas.Rows[e.RowIndex];
            txtCodigo.Text = row.Cells["codigo"].Value?.ToString() ?? "";
            txtNombreAsig.Text = row.Cells["nombre"].Value?.ToString() ?? "";
            txtDescripcion.Text = row.Cells["descripcion"].Value?.ToString() ?? "";
            chkEstadoAsig.Checked = Convert.ToInt32(row.Cells["estado"].Value) == 1;

            _err.SetError(txtCodigo, "");
            _err.SetError(txtNombreAsig, "");
            _err.SetError(txtDescripcion, "");
        }

        private async void btnAsigGuardar_Click(object sender, EventArgs e)
        {
            try
            {
                if (!ValidarAsignaturaForm()) return;

                int id = await _svc.InsertAsignaturaAsync(
                    txtCodigo.Text.Trim(),
                    txtNombreAsig.Text.Trim(),
                    txtDescripcion.Text.Trim(),
                    chkEstadoAsig.Checked
                );
                await CargarAsignaturas(txtBuscarAsig.Text.Trim());
                lblStatus.Text = $"Asignatura creada (ID {id}).";

                await _svc.RegistrarAuditoriaAsync(_userId, null, "crear_asignatura",
                    $"Código {txtCodigo.Text.Trim()}");
            }
            catch (Exception ex)
            {
                lblStatus.Text = EsDuplicado(ex) ? $"El código '{txtCodigo.Text.Trim()}' ya existe." : "Error al guardar.";
            }
        }

        private async void btnAsigActualizar_Click(object sender, EventArgs e)
        {
            if (dgvAsignaturas.CurrentRow == null) { MessageBox.Show("Selecciona una asignatura."); return; }
            int id = Convert.ToInt32(dgvAsignaturas.CurrentRow.Cells["id"].Value);
            try
            {
                if (!ValidarAsignaturaForm()) return;

                await _svc.UpdateAsignaturaAsync(
                    id,
                    txtCodigo.Text.Trim(),
                    txtNombreAsig.Text.Trim(),
                    txtDescripcion.Text.Trim(),
                    chkEstadoAsig.Checked
                );
                await CargarAsignaturas(txtBuscarAsig.Text.Trim());
                lblStatus.Text = $"Asignatura actualizada (ID {id}).";

                await _svc.RegistrarAuditoriaAsync(_userId, null, "actualizar_asignatura",
                    $"Código {txtCodigo.Text.Trim()}");
            }
            catch (Exception ex)
            {
                lblStatus.Text = EsDuplicado(ex) ? $"El código '{txtCodigo.Text.Trim()}' ya existe." : "Error al actualizar.";
            }
        }

        private async void btnAsigEliminar_Click(object sender, EventArgs e)
        {
            if (dgvAsignaturas.CurrentRow == null) { MessageBox.Show("Selecciona una asignatura."); return; }
            int id = Convert.ToInt32(dgvAsignaturas.CurrentRow.Cells["id"].Value);
            if (MessageBox.Show($"¿Eliminar asignatura {id}?", "Confirmar", MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            try
            {
                await _svc.DeleteAsignaturaAsync(id);
                await CargarAsignaturas(txtBuscarAsig.Text.Trim());
                lblStatus.Text = $"Asignatura eliminada (ID {id}).";

                await _svc.RegistrarAuditoriaAsync(_userId, null, "eliminar_asignatura", $"ID {id}");
                LimpiarAsignatura();
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo eliminar: " + ex.Message);
            }
        }

        private static bool EsRolDocente(object rolObj)
        {
            var nombre = rolObj switch
            {
                null => "",
                string s => s,
                _ => rolObj.GetType().GetProperty("Nombre")?.GetValue(rolObj)?.ToString() ?? ""
            };
            if (string.IsNullOrWhiteSpace(nombre)) return false;
            nombre = nombre.Trim().ToLowerInvariant();
            return nombre.Contains("docente") || nombre.Contains("prof") || nombre.Contains("maestr");
        }

        private static bool EsRolEstudiante(object rolObj)
        {
            var nombre = rolObj switch
            {
                null => "",
                string s => s,
                _ => rolObj.GetType().GetProperty("Nombre")?.GetValue(rolObj)?.ToString() ?? ""
            };
            if (string.IsNullOrWhiteSpace(nombre)) return false;
            nombre = nombre.Trim().ToLowerInvariant();
            return nombre.Contains("estudiante") || nombre.Contains("alumn");
        }

        // ================== REPORTES ==================
        private async void btnGenerarReporte_Click(object sender, EventArgs e)
        {
            try
            {
                if (!ValidarRangoFechas(dtDesde.Value.Date, dtHasta.Value.Date, "Reportes")) return;

                var tipo = cbTipoReporte.SelectedItem?.ToString() ?? "";
                DataTable dt;
                if (tipo.StartsWith("Promedios"))
                    dt = await _svc.ReportePromediosAsync(dtDesde.Value.Date, dtHasta.Value.Date);
                else if (tipo.StartsWith("Asistencia"))
                    dt = await _svc.ReporteAsistenciasAsync(dtDesde.Value.Date, dtHasta.Value.Date);
                else
                    dt = await _svc.ReporteCalificacionesGlobalAsync(dtDesde.Value.Date, dtHasta.Value.Date);

                dgvReportes.DataSource = dt;
                lblStatus.Text = $"Reporte generado: {dt.Rows.Count} filas.";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al generar reporte: " + ex.Message);
            }
        }

        private void btnExportarReporte_Click(object sender, EventArgs e)
            => ExportarDataGrid(dgvReportes, "reporte.csv");

        // ================== AUDITORÍA ==================
        private async Task FiltrarAuditoriaAsync()
        {
            try
            {
                if (!ValidarRangoFechas(dtAudDesde.Value.Date, dtAudHasta.Value.Date, "Auditoría")) return;

                string? accion = cbAccion.SelectedItem?.ToString();
                if (!string.IsNullOrWhiteSpace(accion) &&
                    accion.Trim().Equals("Todas", StringComparison.OrdinalIgnoreCase))
                    accion = null;

                string? usuario = string.IsNullOrWhiteSpace(txtFiltroUsuario.Text)
                                    ? null
                                    : txtFiltroUsuario.Text.Trim();

                var dt = await _svc.AuditoriaAsync(
                    usuario,
                    accion,
                    dtAudDesde.Value.Date,
                    dtAudHasta.Value.Date
                );

                dgvAuditoria.DataSource = dt;
                lblStatus.Text = $"Auditoría: {dt.Rows.Count} eventos.";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al consultar auditoría: " + ex.Message);
            }
        }

        // Acciones por defecto + dinámicas de BD
        private static readonly string[] AccionesDefecto = new[]
        {
            "Todas",
            "asignar_tarea",
            "registro_asistencia",
            "matricular",
            "crear_usuario", "actualizar_usuario", "eliminar_usuario", "reset_password",
            "crear_asignatura", "actualizar_asignatura", "eliminar_asignatura",
            "asignar_docente"
        };

        private async Task CargarAccionesAsync()
        {
            var set = new HashSet<string>(AccionesDefecto.Skip(1), StringComparer.OrdinalIgnoreCase);

            try
            {
                var desdeBd = await _svc.GetAccionesAuditoriaAsync();
                set.UnionWith(desdeBd);
            }
            catch { /* si falla, seguimos con las de defecto */ }

            var fuente = new List<string> { "Todas" };
            fuente.AddRange(set.OrderBy(x => x));

            cbAccion.DataSource = fuente;
            cbAccion.SelectedIndex = 0;
        }

        private void btnExportAud_Click(object sender, EventArgs e)
            => ExportarDataGrid(dgvAuditoria, "auditoria.csv");

        // ================== Exportación CSV ==================
        private void ExportarDataGrid(DataGridView grid, string sugerido)
        {
            if (grid.DataSource is not DataTable dt || dt.Rows.Count == 0)
            { MessageBox.Show("Nada para exportar."); return; }

            using var sfd = new SaveFileDialog
            {
                Title = "Exportar CSV",
                FileName = sugerido,
                Filter = "CSV (*.csv)|*.csv|Todos (*.*)|*.*"
            };
            if (sfd.ShowDialog() != DialogResult.OK) return;

            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", dt.Columns.Cast<DataColumn>().Select(c => c.ColumnName)));

            foreach (DataRow r in dt.Rows)
                sb.AppendLine(string.Join(";", r.ItemArray.Select(v => v?.ToString()?.Replace(";", ",") ?? "")));

            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show("Exportado.");
        }

        // ======== Saludo bonito =========
        private static string SaludoSegunHora(DateTime ahora)
        {
            int h = ahora.Hour;
            if (h < 12) return "¡Buenos días";
            if (h < 19) return "¡Buenas tardes";
            return "¡Buenas noches";
        }

        private void ActualizarSaludoEncabezado()
        {
            string nombreMostrar = string.IsNullOrWhiteSpace(_nombre) ? "Estudiante" : _nombre.Trim();
            string saludo = $"{SaludoSegunHora(DateTime.Now)}, {nombreMostrar}! 👋";
            if (lblSaludo != null) lblSaludo.Text = saludo;
        }

        private void btncerrar_Click(object sender, EventArgs e)
        {
            var host = Application.OpenForms.OfType<Form1>().FirstOrDefault();
            host?.NavigateToLogin();
        }
    }
}