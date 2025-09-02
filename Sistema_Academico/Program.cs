// Program.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using ThreadingTimer = System.Threading.Timer;  // evita ambigüedad con Windows.Forms.Timer

namespace Sistema_Academico
{
    internal static class Program
    {
        // Servicio compartido para toda la app
        public static MySqlAcademicService? Svc { get; private set; }

        // Flag global para que las pantallas deshabiliten funciones que requieren SQL
        public static bool IsOffline { get; set; } = false;

        // Timer para reprocesar pendientes Mongo -> SQL
        private static ThreadingTimer? _syncTimer;

        [STAThread]   // MUY IMPORTANTE para WinForms/diálogos
        static void Main()
        {
            // ========= (Opcional) Variables de entorno para Mongo Atlas =========
            // Cambia las credenciales/cadena si es necesario.
            Environment.SetEnvironmentVariable(
                "ATLAS_CONN",
                "mongodb+srv://mt5749654:i6pVuswQI98p7QeS@cluster0.4g4q0bv.mongodb.net/?retryWrites=true&w=majority&appName=Cluster0"
            );
            Environment.SetEnvironmentVariable("ATLAS_DB", "SistemaAcademico");

            ApplicationConfiguration.Initialize();

            // Crea el servicio antes de abrir cualquier form
            Svc = new MySqlAcademicService();

            // Crea el formulario principal
            var main = new Form1();

            // ========= Health checks y seeding cuando la UI ya está activa =========
            main.Shown += async (_, __) =>
            {
                // ---- Pings de salud ----
                bool mongoOk = false, sqlOk = false;

                try { mongoOk = await Svc!.PingMongoAsync(); }
                catch (Exception ex) { Debug.WriteLine($"[Startup] Mongo ERROR: {ex.Message}"); }

                try
                {
                    // Fuerza conexión a MySQL
                    await Svc!.GetRolesAsync();
                    sqlOk = true;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Startup] MySQL ERROR: {ex.Message}");
                    sqlOk = false;
                }

                // Determina modo offline
                if (!sqlOk)
                {
                    IsOffline = true;
                    string msg = mongoOk
                        ? "No se pudo conectar a MySQL.\n\nSe habilitará el MODO OFFLINE (se usará el respaldo de Mongo cuando sea posible)."
                        : "No se pudo conectar a MySQL ni verificar Mongo.\n\nSe intentará MODO OFFLINE usando datos previos si existen.";
                    MessageBox.Show(msg, "Sin conexión", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    IsOffline = false;
                    Debug.WriteLine("[Startup] MySQL OK");
                }

                // ---- Seeder opcional (desactivado por defecto) ----
                const bool RUN_SEEDER = false;
                if (RUN_SEEDER)
                {
                    try
                    {
                        var ids = new[] { 10, 12, 14, 16, 17, 18, 19, 24, 25, 26 };
                        var tipos = new[] { 1, 2, 3 }; // 1=Notas, 2=Matrícula, 3=Asistencia

                        string? pdfPath = @"C:\temp\cert_prueba.pdf";
                        if (!File.Exists(pdfPath))
                        {
                            var dir = Path.GetDirectoryName(pdfPath!);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                                Directory.CreateDirectory(dir!);

                            using var ofd = new OpenFileDialog
                            {
                                Title = "Selecciona un PDF para sembrar como certificado",
                                Filter = "PDF (*.pdf)|*.pdf",
                                CheckFileExists = true
                            };
                            if (ofd.ShowDialog(main) == DialogResult.OK)
                                pdfPath = ofd.FileName;
                            else
                                pdfPath = null;
                        }

                        if (!string.IsNullOrEmpty(pdfPath) && File.Exists(pdfPath))
                        {
                            var pdf = File.ReadAllBytes(pdfPath);
                            foreach (var id in ids)
                                foreach (var t in tipos)
                                    await Svc!.SubirCertificadoAsync(id, t, pdf);

                            MessageBox.Show(
                                "Certificados sembrados.\n\nDesactiva RUN_SEEDER para que no se repita.",
                                "Seeder OK",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information
                            );
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(
                            "Seeder certificados: " + ex.Message,
                            "Error en seeding",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error
                        );
                    }
                }

                // ---- Sincronizador: reintenta aplicar pendientes Mongo->SQL cada 30s ----
                _syncTimer = new ThreadingTimer(async _ =>
                {
                    try
                    {
                        if (Svc != null)
                        {
                            // Si SQL ya volvió, esta llamada aplicará la cola
                            int applied = await Svc.ProcessPendingFromMongoAsync(100);
                            if (applied > 0)
                                Debug.WriteLine($"[Sync] Aplicados {applied} pendientes Mongo->SQL");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[Sync] Error: {ex.Message}");
                    }
                },
                null,
                dueTime: TimeSpan.FromSeconds(10),   // primer intento a los 10s
                period: TimeSpan.FromSeconds(30));   // luego cada 30s
            };

            // Limpieza al salir
            Application.ApplicationExit += (_, __) =>
            {
                _syncTimer?.Dispose();
                _syncTimer = null;
            };

            // Arranca el loop de mensajes (hilo STA)
            Application.Run(main);
        }
    }
}
