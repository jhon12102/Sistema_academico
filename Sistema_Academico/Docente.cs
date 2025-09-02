using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Drawing;               // <- para Font/Color/Point
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Sistema_Academico
{
    public partial class Docente : Form
    {
        // Servicio de datos (usa el singleton si está disponible)
        private readonly MySqlAcademicService _svc = Program.Svc ?? new MySqlAcademicService();

        // Contexto del docente
        private readonly int _userId;        // id del docente (usuario)
        private readonly string _nombre;     // nombre para mostrar

        // UI helpers
        private readonly ErrorProvider _err = new ErrorProvider();

        // Saludo
        private Label? _lblSaludo;

        // ===== Constructor recomendado (desde login) =====
        public Docente(int userId, string nombre)
        {
            InitializeComponent();

            _userId = userId;
            _nombre = nombre ?? string.Empty;

            // ErrorProvider
            _err.ContainerControl = this;
            _err.BlinkStyle = ErrorBlinkStyle.NeverBlink;

            // Título (se ocultará si agregamos el saludo)
            Text = string.IsNullOrWhiteSpace(_nombre) ? "Panel del Docente" : $"Panel del Docente – {_nombre}";
            var lblAntiguo = Controls.Find("lblTitulo", true).FirstOrDefault() as Label;
            if (lblAntiguo != null)
            {
                lblAntiguo.Visible = false; // evitamos duplicado
            }

            // ======= Saludo bonito arriba-izquierda =======
            _lblSaludo = new Label
            {
                Name = "lblSaludo",
                AutoSize = true,
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                ForeColor = Color.FromArgb(23, 105, 170),   // azul amable
                Location = new Point(10, 10),
                Text = "" // se setea abajo
            };
            Controls.Add(_lblSaludo);
            _lblSaludo.BringToFront();
            ActualizarSaludo();

            // Validaciones de entrada (nota/fechas/textos)
            ConfigurarValidacionesUI();

            // Eventos (nombres únicos para evitar ambigüedades)
            this.Load += OnDocenteLoad;
            lstAsignaturas.SelectedIndexChanged += OnAsignaturaChanged;
            btnGuardarNota.Click += OnGuardarNota;
            btnRegistrarAsistencia.Click += OnRegistrarAsistencia;
            btnAsignarTarea.Click += OnAsignarTarea;
            btnCerrarSesion.Click += OnCerrarSesion;
            chkCertificados.CheckedChanged += OnChkCertificadosChanged;
        }

        // ===== Constructor sin parámetros (compatibilidad/pruebas) =====
        public Docente() : this(5, "Docente") { }

        // ===== Helpers de saludo =====
        private static string SaludoSegunHora(DateTime t)
        {
            int h = t.Hour;
            if (h < 12) return "¡Buenos días";
            if (h < 19) return "¡Buenas tardes";
            return "¡Buenas noches";
        }

        private void ActualizarSaludo()
        {
            if (_lblSaludo == null) return;
            _lblSaludo.Text = $"{SaludoSegunHora(DateTime.Now)}, Prof. {_nombre} 👋";
        }

        // ================== LOAD ==================
        private async void OnDocenteLoad(object sender, EventArgs e)
        {
            try
            {
                // Parciales
                var parciales = await _svc.GetParcialesAsync();
                BindCombo(cbParcial, parciales);

                // Estados asistencia
                var estados = await _svc.GetEstadosAsistenciaAsync();
                BindCombo(cbEstado, estados);

                // Asignaturas del docente
                var asigns = await _svc.GetAsignaturasDocenteAsync(_userId);
                BindList(lstAsignaturas, asigns);

                // Defaults de fechas
                dtpAsistencia.Value = DateTime.Today;
                dtpEntrega.Value = DateTime.Today.AddDays(7);

                if (lstAsignaturas.Items.Count > 0)
                {
                    lstAsignaturas.SelectedIndex = 0;
                    var asigId = GetSelectedIdFromListBox(lstAsignaturas);
                    if (asigId != null) await CargarEstudiantesDeAsignatura(asigId.Value);
                }

                // refresca el saludo por si cambió la hora entre construcción y load
                ActualizarSaludo();
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show("Error de enlace de datos. Revisa nombres de columnas/propiedades.\n" + ex.Message);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al cargar: " + ex.Message);
            }
        }

        // ================== VALIDACIONES UI ==================
        private void ConfigurarValidacionesUI()
        {
            // NumericUpDown de nota (0–100 con 2 decimales)
            if (numNota != null)
            {
                numNota.Minimum = 0;
                numNota.Maximum = 100;
                numNota.DecimalPlaces = 2;
                numNota.Increment = 0.25M;
                numNota.ThousandsSeparator = false;
            }

            // Título de la tarea: mínimo 3, letras/números/espacios/puntuación simple
            txtTituloTarea.MaxLength = 100;
            txtTituloTarea.KeyPress += (s, e) =>
            {
                if (char.IsControl(e.KeyChar)) return;
                // Permitimos letras, dígitos, espacio y signos básicos
                if (!(char.IsLetterOrDigit(e.KeyChar) || char.IsWhiteSpace(e.KeyChar) || "-_.,'¡!¿?:;()[]".Contains(e.KeyChar)))
                    e.Handled = true;
            };
            txtTituloTarea.Leave += (s, e) => txtTituloTarea.Text = NormalizaEspacios(txtTituloTarea.Text);

            // Descripción: solo normalizamos espacios; validamos longitud al guardar
            txtTarea.MaxLength = 2000;
            txtTarea.Leave += (s, e) => txtTarea.Text = NormalizaEspacios(txtTarea.Text);
        }

        private static string NormalizaEspacios(string s)
            => Regex.Replace((s ?? "").Trim(), @"\s{2,}", " ");

        private void ClearErrors()
        {
            _err.SetError(lstAsignaturas, "");
            _err.SetError(cbParcial, "");
            _err.SetError(cbEstado, "");
            _err.SetError(cbEstudiante, "");
            _err.SetError(numNota, "");
            _err.SetError(txtTituloTarea, "");
            _err.SetError(txtTarea, "");
            _err.SetError(dtpAsistencia, "");
            _err.SetError(dtpEntrega, "");
        }

        private bool ValidarNotaForm(out int asignaturaId, out int estudianteId, out int parcialId, out decimal nota)
        {
            ClearErrors();
            asignaturaId = estudianteId = parcialId = 0;
            nota = 0;

            var asigId = GetSelectedIdFromListBox(lstAsignaturas);
            var estId = GetSelectedIdFromCombo(cbEstudiante);
            var parcId = GetSelectedIdFromCombo(cbParcial);

            bool ok = true;

            if (asigId == null) { _err.SetError(lstAsignaturas, "Selecciona una asignatura."); ok = false; }
            if (estId == null) { _err.SetError(cbEstudiante, "Selecciona un estudiante."); ok = false; }
            if (parcId == null) { _err.SetError(cbParcial, "Selecciona un parcial."); ok = false; }

            decimal n = (decimal)numNota.Value;
            if (n < 0 || n > 100)
            {
                _err.SetError(numNota, "La nota debe estar entre 0 y 100.");
                ok = false;
            }

            if (!ok) return false;

            asignaturaId = asigId.Value;
            estudianteId = estId.Value;
            parcialId = parcId.Value;
            nota = Math.Round(n, 2);
            return true;
        }

        private bool ValidarAsistenciaForm(out int asignaturaId, out int estudianteId, out int estadoId, out DateTime fecha)
        {
            ClearErrors();
            asignaturaId = estudianteId = estadoId = 0;
            fecha = dtpAsistencia.Value;

            var asigId = GetSelectedIdFromListBox(lstAsignaturas);
            var estId = GetSelectedIdFromCombo(cbEstudiante);
            var estAsi = GetSelectedIdFromCombo(cbEstado);

            bool ok = true;

            if (asigId == null) { _err.SetError(lstAsignaturas, "Selecciona una asignatura."); ok = false; }
            if (estId == null) { _err.SetError(cbEstudiante, "Selecciona un estudiante."); ok = false; }
            if (estAsi == null) { _err.SetError(cbEstado, "Selecciona el estado."); ok = false; }

            // Por defecto no dejamos marcar asistencia futura
            if (dtpAsistencia.Value.Date > DateTime.Today)
            {
                _err.SetError(dtpAsistencia, "La fecha de asistencia no puede ser futura.");
                ok = false;
            }

            if (!ok) return false;

            asignaturaId = asigId.Value;
            estudianteId = estId.Value;
            estadoId = estAsi.Value;
            fecha = dtpAsistencia.Value;
            return true;
        }

        private bool ValidarTareaForm(out int asignaturaId, out string titulo, out string descripcion, out DateTime fechaEntrega)
        {
            ClearErrors();
            asignaturaId = 0; titulo = ""; descripcion = ""; fechaEntrega = dtpEntrega.Value;

            var asigId = GetSelectedIdFromListBox(lstAsignaturas);
            bool ok = true;

            if (asigId == null)
            {
                _err.SetError(lstAsignaturas, "Selecciona una asignatura.");
                ok = false;
            }

            titulo = NormalizaEspacios(txtTituloTarea.Text);
            descripcion = NormalizaEspacios(txtTarea.Text);

            if (!Regex.IsMatch(titulo, @"^[\p{L}0-9 \-_.,'¡!¿?:;()\[\]]{3,}$"))
            {
                _err.SetError(txtTituloTarea, "Título mínimo 3 caracteres. Evita símbolos raros.");
                ok = false;
            }

            if (descripcion.Length < 5)
            {
                _err.SetError(txtTarea, "Describe la tarea (mínimo 5 caracteres).");
                ok = false;
            }

            // No permitir entrega en el pasado (ajusta si quieres permitirlo)
            if (dtpEntrega.Value.Date < DateTime.Today)
            {
                _err.SetError(dtpEntrega, "La fecha de entrega no puede ser pasada.");
                ok = false;
            }

            if (!ok) return false;

            txtTituloTarea.Text = titulo;
            txtTarea.Text = descripcion;
            asignaturaId = asigId!.Value;
            fechaEntrega = dtpEntrega.Value;
            return true;
        }

        // ================== HELPERS DE ENLACE ==================
        private static void BindCombo(ComboBox combo, object data)
        {
            combo.DataSource = null;

            if (data is DataTable dt)
            {
                combo.DisplayMember = dt.Columns.Contains("nombre") ? "nombre" : dt.Columns[1].ColumnName;
                combo.ValueMember = dt.Columns.Contains("id") ? "id" : dt.Columns[0].ColumnName;
                combo.DataSource = dt;
                return;
            }

            if (data is IEnumerable<(int, string)> tuples)
            {
                combo.DisplayMember = "Item2";
                combo.ValueMember = "Item1";
                combo.DataSource = tuples.ToList();
                return;
            }

            if (data is IEnumerable enumerable)
            {
                var first = enumerable.Cast<object>().FirstOrDefault();
                if (first != null)
                {
                    var props = first.GetType().GetProperties();
                    var pNombre = props.FirstOrDefault(p => string.Equals(p.Name, "Nombre", StringComparison.OrdinalIgnoreCase))
                                  ?? props.FirstOrDefault(p => p.PropertyType == typeof(string));
                    var pId = props.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase))
                              ?? props.FirstOrDefault(p => p.PropertyType == typeof(int));

                    if (pNombre != null && pId != null)
                    {
                        combo.DisplayMember = pNombre.Name;
                        combo.ValueMember = pId.Name;
                        combo.DataSource = enumerable;
                        return;
                    }
                }
            }

            throw new ArgumentException("Fuente de datos no soportada para ComboBox.");
        }

        private static void BindList(ListBox list, object data)
        {
            list.DataSource = null;

            if (data is DataTable dt)
            {
                list.DisplayMember = dt.Columns.Contains("nombre") ? "nombre" : dt.Columns[1].ColumnName;
                list.ValueMember = dt.Columns.Contains("id") ? "id" : dt.Columns[0].ColumnName;
                list.DataSource = dt;
                return;
            }

            if (data is IEnumerable<(int, string)> tuples)
            {
                list.DisplayMember = "Item2";
                list.ValueMember = "Item1";
                list.DataSource = tuples.ToList();
                return;
            }

            if (data is IEnumerable enumerable)
            {
                var first = enumerable.Cast<object>().FirstOrDefault();
                if (first != null)
                {
                    var props = first.GetType().GetProperties();
                    var pNombre = props.FirstOrDefault(p => string.Equals(p.Name, "Nombre", StringComparison.OrdinalIgnoreCase))
                                  ?? props.FirstOrDefault(p => p.PropertyType == typeof(string));
                    var pId = props.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase))
                              ?? props.FirstOrDefault(p => p.PropertyType == typeof(int));

                    if (pNombre != null && pId != null)
                    {
                        list.DisplayMember = pNombre.Name;
                        list.ValueMember = pId.Name;
                        list.DataSource = enumerable;
                        return;
                    }
                }
            }

            throw new ArgumentException("Fuente de datos no soportada para ListBox.");
        }

        private static int? GetSelectedIdFromCombo(ComboBox combo)
        {
            if (combo.SelectedValue is int vi) return vi;
            if (combo.SelectedItem is ValueTuple<int, string> t) return t.Item1;

            var item = combo.SelectedItem;
            if (item == null) return null;

            var prop = item.GetType().GetProperty("Id") ?? item.GetType().GetProperty("id");
            if (prop != null && prop.PropertyType == typeof(int))
                return (int)prop.GetValue(item);

            return null;
        }

        private static int? GetSelectedIdFromListBox(ListBox list)
        {
            if (list.SelectedValue is int vi) return vi;
            if (list.SelectedItem is ValueTuple<int, string> t) return t.Item1;

            var item = list.SelectedItem;
            if (item == null) return null;

            var prop = item.GetType().GetProperty("Id") ?? item.GetType().GetProperty("id");
            if (prop != null && prop.PropertyType == typeof(int))
                return (int)prop.GetValue(item);

            return null;
        }

        // ================== UTIL: Cargar estudiantes por asignatura ==================
        private async System.Threading.Tasks.Task CargarEstudiantesDeAsignatura(int asignaturaId)
        {
            try
            {
                var ests = await _svc.GetEstudiantesPorAsignaturaAsync(asignaturaId);
                BindCombo(cbEstudiante, ests);
                if (cbEstudiante.Items.Count > 0) cbEstudiante.SelectedIndex = 0;
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show("Error de enlace de estudiantes: " + ex.Message);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al cargar estudiantes: " + ex.Message);
            }
        }

        // ================== CAMBIO DE ASIGNATURA ==================
        private async void OnAsignaturaChanged(object sender, EventArgs e)
        {
            var asigId = GetSelectedIdFromListBox(lstAsignaturas);
            if (asigId != null)
                await CargarEstudiantesDeAsignatura(asigId.Value);
        }

        // ================== GUARDAR NOTA ==================
        private async void OnGuardarNota(object sender, EventArgs e)
        {
            if (!ValidarNotaForm(out int asigId, out int estId, out int parcId, out decimal nota)) return;

            try
            {
                // GuardarNotaAsync(int estudianteId, int asignaturaId, int docenteId, int parcialId, decimal nota, int? actorId = null, string? actorTexto = null)
                await _svc.GuardarNotaAsync(
                    estudianteId: estId,
                    asignaturaId: asigId,
                    docenteId: _userId,
                    parcialId: parcId,
                    nota: nota,
                    actorId: _userId   // opcional para auditoría
                );

                MessageBox.Show("✅ Nota guardada.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al guardar nota: " + ex.Message);
            }
        }

        // ================== REGISTRAR ASISTENCIA ==================
        private async void OnRegistrarAsistencia(object sender, EventArgs e)
        {
            if (!ValidarAsistenciaForm(out int asigId, out int estId, out int estadoId, out DateTime fecha)) return;

            try
            {
                // RegistrarAsistenciaAsync(int estudianteId, int asignaturaId, int docenteId, DateTime fecha, int estadoId, int? actorId = null, string? actorTexto = null)
                await _svc.RegistrarAsistenciaAsync(
                    estudianteId: estId,
                    asignaturaId: asigId,
                    docenteId: _userId,
                    fecha: fecha,
                    estadoId: estadoId,
                    actorId: _userId
                );

                MessageBox.Show("✅ Asistencia registrado.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al registrar asistencia: " + ex.Message);
            }
        }

        // ================== ASIGNAR TAREA ==================
        private async void OnAsignarTarea(object sender, EventArgs e)
        {
            if (!ValidarTareaForm(out int asigId, out string titulo, out string descripcion, out DateTime entrega)) return;

            try
            {
                // AsignarTareaAsync(int asignaturaId, int docenteId, string titulo, string descripcion, DateTime fechaEntrega, int? actorId = null, string? actorTexto = null)
                await _svc.AsignarTareaAsync(
                    asignaturaId: asigId,
                    docenteId: _userId,
                    titulo: titulo,
                    descripcion: descripcion,
                    fechaEntrega: entrega,
                    actorId: _userId
                );

                MessageBox.Show("✅ Tarea asignada.");
                txtTituloTarea.Clear();
                txtTarea.Clear();
                dtpEntrega.Value = DateTime.Today.AddDays(7);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al asignar tarea: " + ex.Message);
            }
        }

        // ================== CERTIFICADOS (consulta rápida) ==================
        private async void OnChkCertificadosChanged(object sender, EventArgs e)
        {
            if (!chkCertificados.Checked) return;
            try
            {
                var estId = GetSelectedIdFromCombo(cbEstudiante);
                if (estId != null)
                {
                    var count = await _svc.CountCertificadosAsync(estId.Value);
                    MessageBox.Show(count > 0 ? $"Tiene {count} certificado(s)." : "Sin certificados.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al consultar certificados: " + ex.Message);
            }
            finally
            {
                chkCertificados.Checked = false; // volver al estado original
            }
        }

        // ================ Cerrar sesión: volver al login =================
        private void OnCerrarSesion(object sender, EventArgs e)
        {
            var host = Application.OpenForms.OfType<Form1>().FirstOrDefault();
            host?.NavigateToLogin();
        }



        private void Docente_Load(object sender, EventArgs e) { }
    }
}
