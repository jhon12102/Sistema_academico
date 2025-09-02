using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;               // OfType<Form1>, Linq
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sistema_Academico
{
    public partial class Estudiante : Form
    {
        private readonly MySqlAcademicService _svc;

        private readonly int _userId;
        private readonly string _nombre;

        public Estudiante(int userId, string nombre)
        {
            InitializeComponent();

            // Evita selecciones predefinidas del diseñador
            cbParcial.SelectedIndex = -1;
            cbTipoCertificado.SelectedIndex = -1;
            lstAsignaturas.SelectedIndex = -1;

            _svc = Program.Svc ?? new MySqlAcademicService();
            _userId = userId;
            _nombre = nombre ?? string.Empty;

            // QuestPDF (licencia community)
            QuestPDF.Settings.License = LicenseType.Community;

            // Título de ventana
            Text = string.IsNullOrWhiteSpace(_nombre)
                ? "Panel del Estudiante"
                : $"Panel del Estudiante – {_nombre}";

            // Saludo inicial (encabezado superior)
            ActualizarSaludoEncabezado();

            // (compatibilidad) Si existiera un lblTitulo, actualízalo
            var lbl = Controls.Find("lblTitulo", true);
            if (lbl.Length > 0 && lbl[0] is Label l)
                l.Text = $"Bienvenido, {_nombre}";

            // Eventos
            Load += OnEstudianteLoad;
            lstAsignaturas.SelectedIndexChanged += OnAsignaturasChanged;
            cbParcial.SelectedIndexChanged += OnParcialChanged;
            btnDescargarCert.Click += OnDescargarCert;
            btnActualizar.Click += OnActualizar;
            btnCerrarSesion.Click += OnCerrarSesion;

            if (dgvNotas != null) dgvNotas.ReadOnly = true;
            if (dgvTareas != null) dgvTareas.ReadOnly = true;

            cbParcial.DropDownStyle = ComboBoxStyle.DropDownList;
            cbTipoCertificado.DropDownStyle = ComboBoxStyle.DropDownList;
        }

        public Estudiante() : this(7, "Estudiante") { }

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
            if (lblSaludo != null) lblSaludo.Text = saludo;  // lblSaludo debe existir en el Designer (en negrita)
        }

        // ================== LOAD ==================
        private async void OnEstudianteLoad(object? sender, EventArgs e)
        {
            try
            {
                // Actualiza saludo por si el form abrió después de medianoche o cambió el nombre
                ActualizarSaludoEncabezado();

                // Quitar eventos mientras bindeamos
                lstAsignaturas.SelectedIndexChanged -= OnAsignaturasChanged;
                cbParcial.SelectedIndexChanged -= OnParcialChanged;

                // Bind seguro
                var parciales = await _svc.GetParcialesAsync();
                SafeBindComboKvp(cbParcial, parciales, addTodos: true);

                var tipos = await _svc.GetTiposCertificadosAsync();
                SafeBindComboKvp(cbTipoCertificado, tipos, addTodos: false);

                var asigns = await _svc.GetAsignaturasEstudianteAsync(_userId);
                SafeBindList(lstAsignaturas, asigns);

                // Asegurar handle antes de seleccionar
                await WaitHandleCreatedAsync();
                if (IsDisposed) return;

                if (cbParcial.Items.Count > 0 && cbParcial.SelectedIndex < 0)
                    cbParcial.SelectedIndex = 0; // "Todos"

                if (lstAsignaturas.Items.Count > 0 && lstAsignaturas.SelectedIndex < 0)
                    lstAsignaturas.SelectedIndex = 0;

                // Re-enganchar eventos
                cbParcial.SelectedIndexChanged += OnParcialChanged;
                lstAsignaturas.SelectedIndexChanged += OnAsignaturasChanged;

                // Datos iniciales
                if (lstAsignaturas.Items.Count > 0)
                    await RefrescarNotasYTareas();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al cargar datos: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ----------------- Helpers de enlace SEGUROS -----------------
        private static void SafeBindComboKvp(ComboBox cb, List<(int id, string nombre)> src, bool addTodos = false)
        {
            cb.BeginUpdate();
            try
            {
                cb.DataSource = null;
                cb.SelectedIndex = -1;

                src ??= new List<(int, string)>();
                if (addTodos) src.Insert(0, (0, "Todos"));

                var data = src.ConvertAll(p => new KeyValuePair<int, string>(p.id, p.nombre));
                cb.DisplayMember = "Value";
                cb.ValueMember = "Key";
                cb.DataSource = data;
            }
            finally { cb.EndUpdate(); }
        }

        private static void SafeBindList(ListBox lb, List<(int id, string nombre)> src)
        {
            lb.BeginUpdate();
            try
            {
                lb.DataSource = null;
                lb.SelectedIndex = -1;

                src ??= new List<(int, string)>();
                var data = src.ConvertAll(p => new KeyValuePair<int, string>(p.id, p.nombre));
                lb.DisplayMember = "Value";
                lb.ValueMember = "Key";
                lb.DataSource = data;
            }
            finally { lb.EndUpdate(); }
        }

        private static bool TryGetSelectedAsignaturaId(ListBox list, out int asigId)
        {
            asigId = 0;
            try
            {
                if (list.SelectedValue is int id && id > 0) { asigId = id; return true; }
            }
            catch { }
            return false;
        }

        private async void OnAsignaturasChanged(object? sender, EventArgs e)
        {
            if (lstAsignaturas.Items.Count == 0 || lstAsignaturas.SelectedIndex < 0) return;
            await RefrescarNotasYTareas();
        }

        private async void OnParcialChanged(object? sender, EventArgs e)
        {
            if (cbParcial.Items.Count == 0 || cbParcial.SelectedIndex < 0) return;
            await RefrescarNotasYTareas(onlyNotas: true);
        }

        // ================== REFRESCAR DATOS ==================
        private async Task RefrescarNotasYTareas(bool onlyNotas = false)
        {
            if (!TryGetSelectedAsignaturaId(lstAsignaturas, out int asigId) || asigId <= 0) return;

            try
            {
                int? parcialId = null;
                if (cbParcial.SelectedIndex >= 0 && cbParcial.SelectedValue is int p && p != 0)
                    parcialId = p;

                DataTable dtNotas = await _svc.GetNotasAsync(_userId, asigId, parcialId);
                dgvNotas.DataSource = dtNotas;

                var promedio = await _svc.GetPromedioAsync(_userId, asigId);
                lblPromedio.Text = $"Promedio: {(promedio ?? 0m):0.00}/100";

                if (onlyNotas) return;

                DataTable dtTareas = await _svc.GetTareasAsync(asigId);
                dgvTareas.DataSource = dtTareas;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al actualizar datos: " + ex.Message);
            }
        }

        private static async Task<string> SaveWithFallbackAsync(byte[] bytes, string preferredPath)
        {
            try
            {
                await Task.Run(() => File.WriteAllBytes(preferredPath, bytes));
                return preferredPath;
            }
            catch (UnauthorizedAccessException)
            {
                var tempPath = GetUniquePath(Path.Combine(
                    Path.GetTempPath(), Path.GetFileName(preferredPath)));
                await Task.Run(() => File.WriteAllBytes(tempPath, bytes));
                return tempPath;
            }
            catch (IOException ioex) when ((ioex.HResult & 0xFFFF) == 32) // sharing violation
            {
                var tempPath = GetUniquePath(Path.Combine(
                    Path.GetTempPath(), Path.GetFileName(preferredPath)));
                await Task.Run(() => File.WriteAllBytes(tempPath, bytes));
                return tempPath;
            }
        }

        // ========= Descargar (generar) certificado en PDF =========
        private async void OnDescargarCert(object? sender, EventArgs e)
        {
            var tipoTexto = (cbTipoCertificado.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(tipoTexto))
            {
                MessageBox.Show("Selecciona un tipo de certificado.");
                return;
            }

            // Sugerir nombre ANTES de generar
            string sugerido = NormalizarNombreArchivo(
                $"{tipoTexto.Replace(' ', '_')}_{_nombre.Replace(' ', '_')}_{DateTime.Now:yyyyMMdd}.pdf",
                "certificado.pdf");

            string? rutaGuardar = PedirRutaGuardar(sugerido);
            if (string.IsNullOrWhiteSpace(rutaGuardar)) return;

            Cursor = Cursors.WaitCursor;
            btnDescargarCert.Enabled = false;
            cbTipoCertificado.Enabled = false;

            try
            {
                // Genera el PDF en segundo plano (no bloquea la UI)
                byte[] pdf = await GenerarCertificadoPdfAsync(tipoTexto).ConfigureAwait(true);

                // Guarda con fallback
                rutaGuardar = await SaveWithFallbackAsync(pdf, rutaGuardar!).ConfigureAwait(true);

                // Auditoría (best effort)
                try
                {
                    await _svc.RegistrarAuditoriaAsync(
                        actorId: _userId, usuarioTexto: null,
                        accion: "certificado_pdf",
                        descripcion: $"tipo:{tipoTexto}; ruta:{rutaGuardar}; bytes:{pdf.Length}"
                    ).ConfigureAwait(true);
                }
                catch { }

                MessageBox.Show($"Certificado guardado en:\n{rutaGuardar}", "Listo",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(rutaGuardar!)
                    {
                        UseShellExecute = true
                    });
                }
                catch { }

                if (cbTipoCertificado.SelectedValue is int tipoId && tipoId > 0)
                {
                    try { await _svc.SubirCertificadoAsync(_userId, tipoId, pdf).ConfigureAwait(true); } catch { }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo generar el certificado: " + ex.Message);
            }
            finally
            {
                Cursor = Cursors.Default;
                btnDescargarCert.Enabled = true;
                cbTipoCertificado.Enabled = true;
            }
        }

        // === Helpers para guardar archivos de forma robusta ===
        private static string GetUniquePath(string path)
        {
            var dir = Path.GetDirectoryName(path)!;
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            string candidate = path;
            int i = 1;
            while (File.Exists(candidate))
                candidate = Path.Combine(dir, $"{name} ({i++}){ext}");
            return candidate;
        }

        private static string? PedirRutaGuardar(string sugerido)
        {
            using var sfd = new SaveFileDialog
            {
                Title = "Guardar certificado",
                FileName = sugerido,
                Filter = "PDF (*.pdf)|*.pdf|Todos (*.*)|*.*",
                AddExtension = true,
                OverwritePrompt = true,
                CheckPathExists = true,
                RestoreDirectory = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            return sfd.ShowDialog() == DialogResult.OK ? sfd.FileName : null;
        }

        // Normaliza: trim, minúsculas, quita tildes y colapsa espacios
        private static string KeyFromText(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var norm = s.Trim().ToLowerInvariant();

            // quitar diacríticos
            norm = norm.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(norm.Length);
            foreach (var ch in norm)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                    sb.Append(ch);
            norm = sb.ToString().Normalize(NormalizationForm.FormC);

            // colapsar espacios
            return Regex.Replace(norm, @"\s+", " ");
        }

        // ====== Generación de certificados con QuestPDF ======
        private async Task<byte[]> GenerarCertificadoPdfAsync(string tipoTexto)
        {
            string key = KeyFromText(tipoTexto);
            var hoy = DateTime.Now;

            // 1) Datos base
            var asigns = await _svc.GetAsignaturasEstudianteAsync(_userId).ConfigureAwait(false);

            // 2) Precargas según tipo
            Dictionary<int, string>? docentesMap = null;
            DataTable? dtAsistencias = null;

            // NOTAS
            bool esNotas = key.StartsWith("nota");
            bool soloMateria = esNotas && key.Contains("mater");
            List<(int id, string nombre, DataTable notas, decimal? promedio)> notasList = new();

            if (esNotas)
            {
                if (soloMateria)
                {
                    if (TryGetSelectedAsignaturaId(lstAsignaturas, out int asigSel))
                    {
                        var dt = await _svc.GetNotasAsync(_userId, asigSel, null).ConfigureAwait(false);
                        var prom = await _svc.GetPromedioAsync(_userId, asigSel).ConfigureAwait(false);
                        var nombre = asigns.FirstOrDefault(a => a.id == asigSel).nombre ?? $"Asignatura {asigSel}";
                        notasList.Add((asigSel, nombre, dt, prom));
                    }
                }
                else
                {
                    var tareas = asigns.Select(async a =>
                    {
                        var dt = await _svc.GetNotasAsync(_userId, a.id, null).ConfigureAwait(false);
                        var prom = await _svc.GetPromedioAsync(_userId, a.id).ConfigureAwait(false);
                        return (a.id, a.nombre, dt, prom);
                    });
                    notasList = (await Task.WhenAll(tareas).ConfigureAwait(false)).ToList();
                }
            }

            // MATRÍCULA
            if (key.StartsWith("matric"))
            {
                try { docentesMap = await _svc.GetDocentesDeAsignaturasAsync(asigns.Select(a => a.id)).ConfigureAwait(false); }
                catch { docentesMap = new Dictionary<int, string>(); }
            }

            // ASISTENCIAS
            if (key.StartsWith("asist"))
            {
                dtAsistencias = await TryGetAsistenciasResumenAsync().ConfigureAwait(false);
            }

            // 3) Construcción del PDF SIN esperas internas
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Margin(36);

                    // Encabezado
                    page.Header().Column(col =>
                    {
                        col.Item().Text("SISTEMA ACADÉMICO")
                            .FontSize(16).SemiBold().FontColor(Colors.Blue.Medium);

                        col.Item().DefaultTextStyle(s => s.FontSize(10))
                            .Text(txt =>
                            {
                                txt.Span("Estudiante: ").SemiBold();
                                txt.Span(_nombre);
                                txt.Span("   •   ID: ").SemiBold();
                                txt.Span(_userId.ToString());
                            });

                        col.Item().Text($"Fecha de emisión: {hoy:dd/MM/yyyy HH:mm}")
                            .FontSize(9).FontColor(Colors.Grey.Darken2);

                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    });

                    // Contenido
                    page.Content().Column(col =>
                    {
                        col.Item().PaddingBottom(10)
                            .Text(GetTitulo(tipoTexto)).FontSize(14).SemiBold();

                        if (esNotas)
                        {
                            if (soloMateria)
                            {
                                if (notasList.Count == 0)
                                {
                                    col.Item().Text("Selecciona una asignatura para generar el certificado por materia.")
                                              .FontColor(Colors.Red.Medium);
                                }
                                else
                                {
                                    var item = notasList[0];
                                    col.Item().PaddingBottom(5).Text($"Asignatura: {item.nombre}").SemiBold();
                                    RenderNotasTabla(col, item.notas, item.promedio, item.nombre);
                                }
                            }
                            else
                            {
                                foreach (var item in notasList)
                                {
                                    col.Item().PaddingTop(8).PaddingBottom(2).Text($"Asignatura: {item.nombre}").SemiBold();
                                    RenderNotasTabla(col, item.notas, item.promedio, item.nombre);
                                }

                                // Promedio general
                                var proms = notasList.Select(n => n.promedio).Where(p => p.HasValue).Select(p => p!.Value).ToList();
                                var promGeneral = proms.Count == 0 ? 0m : Math.Round(proms.Average(), 2);
                                col.Item().PaddingTop(10).Element(e =>
                                {
                                    e.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(6).Background(Colors.Grey.Lighten4)
                                     .Text($"Promedio general (todas las materias): {promGeneral:0.00}/100")
                                     .FontSize(11).SemiBold();
                                });
                            }
                        }
                        else if (key.StartsWith("matric"))
                        {
                            var map = docentesMap ?? new Dictionary<int, string>();
                            col.Item().PaddingBottom(4).Text("Asignaturas matriculadas").SemiBold();

                            col.Item().Table(t =>
                            {
                                t.ColumnsDefinition(c =>
                                {
                                    c.ConstantColumn(40);   // #
                                    c.RelativeColumn(4);    // Materia
                                    c.RelativeColumn(3);    // Docente
                                });

                                t.Header(h =>
                                {
                                    h.Cell().Element(CellHeader).Text("#");
                                    h.Cell().Element(CellHeader).Text("Materia");
                                    h.Cell().Element(CellHeader).Text("Docente");
                                });

                                int i = 1;
                                foreach (var a in asigns)
                                {
                                    var docente = map.TryGetValue(a.id, out var d) ? d : "N/D";
                                    t.Cell().Element(CellBody).Text(i++.ToString());
                                    t.Cell().Element(CellBody).Text(a.nombre);
                                    t.Cell().Element(CellBody).Text(docente);
                                }
                            });
                        }
                        else if (key.StartsWith("asist"))
                        {
                            col.Item().PaddingBottom(4).Text("Resumen de asistencias").SemiBold();
                            if (dtAsistencias == null || dtAsistencias.Rows.Count == 0)
                                col.Item().Text("No hay datos de asistencias disponibles.")
                                          .FontColor(Colors.Grey.Darken1);
                            else
                                RenderDataTable(col, dtAsistencias);
                        }
                        else
                        {
                            col.Item().Text("Tipo de certificado no reconocido. Selecciona: Notas, Notas por materia, Matrícula o Asistencias.")
                                      .FontColor(Colors.Red.Medium);
                        }

                        // Firma
                        col.Item().PaddingTop(16).AlignRight().Text(txt =>
                        {
                            txt.Span("____________________________\n").FontSize(10);
                            txt.Span("Secretaría Académica").FontSize(10);
                        });
                    });

                    // Pie
                    page.Footer()
                        .AlignCenter()
                        .DefaultTextStyle(s => s.FontSize(9).FontColor(Colors.Grey.Medium))
                        .Text(x =>
                        {
                            x.Span("Documento generado por el Sistema Académico • ");
                            x.Span($"{hoy:dd/MM/yyyy HH:mm}");
                        });
                });
            });

            // 4) Generar PDF en background
            return await Task.Run(() => doc.GeneratePdf()).ConfigureAwait(false);
        }

        private string GetTitulo(string tipoTexto)
        {
            var k = KeyFromText(tipoTexto);
            if (k == "notas") return "Certificado de Calificaciones";
            if (k.Contains("nota") && k.Contains("mater")) return "Certificado de Calificaciones por Asignatura";
            if (k.StartsWith("matric")) return "Certificado de Matrícula";
            if (k.StartsWith("asist")) return "Certificado de Asistencias";
            return tipoTexto.Trim();
        }

        // ===== Helpers robustos para columnas =====
        private static string? FindCol(DataTable dt, params string[] names)
        {
            foreach (var n in names)
            {
                var c = dt.Columns.Cast<DataColumn>()
                         .FirstOrDefault(col => string.Equals(col.ColumnName, n, StringComparison.OrdinalIgnoreCase));
                if (c != null) return c.ColumnName;
            }
            return null;
        }

        // === NUEVO: Render de notas SIN async/await (no bloquea el hilo de UI) ===
        private void RenderNotasTabla(ColumnDescriptor col, DataTable dtNotas, decimal? promedio, string asigNombre)
        {
            if (dtNotas == null || dtNotas.Rows.Count == 0)
            {
                col.Item().Text("Sin calificaciones registradas.").FontColor(Colors.Grey.Darken1);
                return;
            }

            string colParcial = FindCol(dtNotas, "parcial", "Parcial", "parcial_nombre") ?? dtNotas.Columns[0].ColumnName;
            string colNota = FindCol(dtNotas, "nota", "Nota", "calificacion") ?? dtNotas.Columns[1].ColumnName;
            string? colFecha = FindCol(dtNotas, "fecha", "Fecha", "creado", "registrado");

            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(3); // parcial
                    c.RelativeColumn(2); // nota
                    if (colFecha != null) c.RelativeColumn(3); // fecha
                });

                t.Header(h =>
                {
                    h.Cell().Element(CellHeader).Text("Parcial");
                    h.Cell().Element(CellHeader).Text("Nota");
                    if (colFecha != null) h.Cell().Element(CellHeader).Text("Fecha");
                });

                foreach (DataRow r in dtNotas.Rows)
                {
                    t.Cell().Element(CellBody).Text(Convert.ToString(r[colParcial]) ?? "");
                    t.Cell().Element(CellBody).Text($"{Convert.ToDecimal(r[colNota]):0.00}");
                    if (colFecha != null)
                    {
                        string f = "";
                        try { f = Convert.ToDateTime(r[colFecha]).ToString("dd/MM/yyyy HH:mm"); }
                        catch { f = Convert.ToString(r[colFecha]) ?? ""; }
                        t.Cell().Element(CellBody).Text(f);
                    }
                }
            });

            col.Item().PaddingTop(4)
               .Text($"Promedio de \"{asigNombre}\": {(promedio ?? 0m):0.00}/100")
               .FontSize(10).Italic();
        }

        // Celdas bonitas
        private static IContainer CellHeader(IContainer c) =>
            c.DefaultTextStyle(x => x.SemiBold())
             .Padding(4).Background(Colors.Grey.Lighten3)
             .BorderBottom(1).BorderColor(Colors.Grey.Lighten1);

        private static IContainer CellBody(IContainer c) =>
            c.PaddingVertical(3).PaddingHorizontal(4)
             .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3);

        // Render genérico de cualquier DataTable (para asistencias u otros)
        private static void RenderDataTable(ColumnDescriptor col, DataTable dt)
        {
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    for (int i = 0; i < dt.Columns.Count; i++)
                        cd.RelativeColumn(1);
                });

                t.Header(h =>
                {
                    foreach (DataColumn dc in dt.Columns)
                        h.Cell().Element(CellHeader).Text(dc.ColumnName);
                });

                foreach (DataRow r in dt.Rows)
                {
                    foreach (DataColumn dc in dt.Columns)
                        t.Cell().Element(CellBody).Text(Convert.ToString(r[dc]) ?? "");
                }
            });
        }

        private static string NormalizarNombreArchivo(string? nombre, string porDefecto)
        {
            var n = string.IsNullOrWhiteSpace(nombre) ? porDefecto : nombre!;
            foreach (var c in Path.GetInvalidFileNameChars())
                n = n.Replace(c, '_');
            if (!n.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) n += ".pdf";
            return n;
        }

        private async void OnActualizar(object? sender, EventArgs e)
            => await RefrescarNotasYTareas();

        private void OnCerrarSesion(object? sender, EventArgs e)
        {
            var host = Application.OpenForms.OfType<Form1>().FirstOrDefault();
            host?.NavigateToLogin();
        }

        private void dgvNotas_CellContentClick(object? sender, DataGridViewCellEventArgs e) { }
        private void dgvTareas_CellContentClick(object? sender, DataGridViewCellEventArgs e) { }
        private void cbTipoCertificado_SelectedIndexChanged(object? sender, EventArgs e) { }

        // ======= Cambiar contraseña =======
        private async void button1_Click(object? sender, EventArgs e)
        {
            string actual = Microsoft.VisualBasic.Interaction.InputBox(
                "Introduce tu contraseña actual:", "Cambiar contraseña", "", -1, -1);
            if (string.IsNullOrWhiteSpace(actual)) return;

            string nueva = Microsoft.VisualBasic.Interaction.InputBox(
                "Introduce la nueva contraseña:\r\n(Mín. 8, mayúscula, minúscula y número; sin espacios)",
                "Cambiar contraseña", "", -1, -1);
            if (string.IsNullOrWhiteSpace(nueva)) return;

            string confirm = Microsoft.VisualBasic.Interaction.InputBox(
                "Confirma la nueva contraseña:", "Cambiar contraseña", "", -1, -1);
            if (!string.Equals(nueva, confirm, StringComparison.Ordinal))
            {
                MessageBox.Show("Las contraseñas no coinciden.", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!PasswordFuerte(nueva, out string motivo))
            {
                MessageBox.Show($"Contraseña débil: {motivo}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                bool ok = await _svc.CambiarPasswordAsync(_userId, actual, nueva);
                if (ok)
                    MessageBox.Show("Contraseña cambiada correctamente.", "Éxito",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    MessageBox.Show("La contraseña actual es incorrecta.", "Error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo cambiar la contraseña: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static bool PasswordFuerte(string pwd, out string motivo)
        {
            motivo = "";
            if (pwd.Length < 8) { motivo = "Debe tener al menos 8 caracteres."; return false; }
            if (pwd.Contains(" ")) { motivo = "No debe contener espacios."; return false; }
            if (!Regex.IsMatch(pwd, @"[a-z]")) { motivo = "Debe tener al menos una minúscula."; return false; }
            if (!Regex.IsMatch(pwd, @"[A-Z]")) { motivo = "Debe tener al menos una mayúscula."; return false; }
            if (!Regex.IsMatch(pwd, @"\d")) { motivo = "Debe tener al menos un número."; return false; }
            return true;
        }

        // ==== Intento de obtener asistencias por reflexión (opcional) ====
        private async Task<DataTable?> TryGetAsistenciasResumenAsync()
        {
            try
            {
                var mi = _svc.GetType().GetMethod("GetAsistenciasResumenEstudianteAsync", new[] { typeof(int) });
                if (mi == null) return null;

                var taskObj = mi.Invoke(_svc, new object[] { _userId });
                if (taskObj is Task<DataTable> tdt) return await tdt;

                if (taskObj is Task t)
                {
                    await t;
                    var prop = t.GetType().GetProperty("Result");
                    if (prop != null) return prop.GetValue(t) as DataTable;
                }
            }
            catch { /* noop */ }

            return null;
        }

        // Espera a que el Form tenga handle antes de tocar UI
        private Task WaitHandleCreatedAsync()
        {
            if (IsHandleCreated) return Task.CompletedTask;

            var tcs = new TaskCompletionSource<object?>();
            EventHandler? h = null;
            h = (s, e) =>
            {
                HandleCreated -= h!;
                tcs.TrySetResult(null);
            };
            HandleCreated += h;
            return tcs.Task;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (Program.IsOffline)
            {
                btnActualizar.Enabled = false;
                btnDescargarCert.Enabled = false;
                lblPromedio.Text = "Modo OFFLINE";
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!IsHandleCreated) e.Cancel = true;
        }

        private void Estudiante_Load(object? sender, EventArgs e) { }
    }
}
