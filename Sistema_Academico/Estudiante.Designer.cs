using System.Drawing;
using System.Windows.Forms;

namespace Sistema_Academico
{
    partial class Estudiante
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
                components.Dispose();
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            // ===== Encabezado (saludo) =====
            this.pnlSaludo = new Panel();
            this.lblSaludo = new Label();
            this.lblTitulo = new Label(); // compatibilidad con tu código existente (lo dejo oculto)

            // ===== Panel principal con 2 columnas =====
            this.tableMain = new TableLayoutPanel();

            // Columna izquierda (filtros / acciones)
            this.grpFiltros = new GroupBox();
            this.lblParcial = new Label();
            this.cbParcial = new ComboBox();
            this.lblTipoCert = new Label();
            this.cbTipoCertificado = new ComboBox();
            this.lblAsignaturas = new Label();
            this.lstAsignaturas = new ListBox();
            this.btnActualizar = new Button();
            this.btnDescargarCert = new Button();
            this.btnCambiarPassword = new Button();
            this.btnCerrarSesion = new Button();

            // Columna derecha (datos)
            this.tableRight = new TableLayoutPanel();
            this.grpNotas = new GroupBox();
            this.dgvNotas = new DataGridView();
            this.lblPromedio = new Label();
            this.grpTareas = new GroupBox();
            this.dgvTareas = new DataGridView();

            // ===== Encabezado =====
            this.pnlSaludo.Dock = DockStyle.Top;
            this.pnlSaludo.Height = 52;
            this.pnlSaludo.BackColor = Color.AliceBlue;
            this.pnlSaludo.Padding = new Padding(12, 8, 12, 8);
            this.pnlSaludo.Name = "pnlSaludo";

            this.lblSaludo.AutoSize = true;
            this.lblSaludo.Font = new Font("Segoe UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
            this.lblSaludo.Text = "¡Hola!";
            this.lblSaludo.Name = "lblSaludo";

            // lblTitulo se deja oculto, pero existe por compatibilidad con tu código actual
            this.lblTitulo.AutoSize = true;
            this.lblTitulo.Visible = false;
            this.lblTitulo.Name = "lblTitulo";
            this.lblTitulo.Text = "Bienvenido";
            this.lblTitulo.Location = new Point(this.lblSaludo.Right + 16, this.lblSaludo.Top);

            this.pnlSaludo.Controls.Add(this.lblSaludo);
            this.pnlSaludo.Controls.Add(this.lblTitulo);

            // ===== Table main =====
            this.tableMain.Dock = DockStyle.Fill;
            this.tableMain.ColumnCount = 2;
            this.tableMain.RowCount = 1;
            this.tableMain.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300F));
            this.tableMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            this.tableMain.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.tableMain.Location = new Point(0, 52);
            this.tableMain.Name = "tableMain";

            // ===== Grupo Filtros (izquierda) =====
            this.grpFiltros.Text = "Panel del estudiante";
            this.grpFiltros.Dock = DockStyle.Fill;
            this.grpFiltros.Padding = new Padding(10);

            this.lblParcial.Text = "Parcial:";
            this.lblParcial.Location = new Point(12, 28);
            this.lblParcial.Size = new Size(60, 18);

            this.cbParcial.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cbParcial.Location = new Point(12, 48);
            this.cbParcial.Name = "cbParcial";
            this.cbParcial.Size = new Size(260, 23);

            this.lblTipoCert.Text = "Tipo de certificado:";
            this.lblTipoCert.Location = new Point(12, 82);
            this.lblTipoCert.Size = new Size(140, 18);

            this.cbTipoCertificado.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cbTipoCertificado.Location = new Point(12, 102);
            this.cbTipoCertificado.Name = "cbTipoCertificado";
            this.cbTipoCertificado.Size = new Size(260, 23);
            this.cbTipoCertificado.SelectedIndexChanged += new System.EventHandler(this.cbTipoCertificado_SelectedIndexChanged);

            this.lblAsignaturas.Text = "Asignaturas:";
            this.lblAsignaturas.Location = new Point(12, 136);
            this.lblAsignaturas.Size = new Size(140, 18);

            this.lstAsignaturas.Location = new Point(12, 156);
            this.lstAsignaturas.Name = "lstAsignaturas";
            this.lstAsignaturas.Size = new Size(260, 124);

            this.btnActualizar.Text = "Actualizar";
            this.btnActualizar.Name = "btnActualizar";
            this.btnActualizar.Location = new Point(12, 292);
            this.btnActualizar.Size = new Size(120, 28);

            this.btnDescargarCert.Text = "Descargar certificado";
            this.btnDescargarCert.Name = "btnDescargarCert";
            this.btnDescargarCert.Location = new Point(152, 292);
            this.btnDescargarCert.Size = new Size(120, 28);

            this.btnCambiarPassword.Text = "Cambiar contraseña";
            this.btnCambiarPassword.Name = "btnCambiarPassword";
            this.btnCambiarPassword.Location = new Point(12, 330);
            this.btnCambiarPassword.Size = new Size(260, 28);
            this.btnCambiarPassword.Click += new System.EventHandler(this.button1_Click);

            this.btnCerrarSesion.Text = "Cerrar sesión";
            this.btnCerrarSesion.Name = "btnCerrarSesion";
            this.btnCerrarSesion.Location = new Point(12, 368);
            this.btnCerrarSesion.Size = new Size(260, 28);

            this.grpFiltros.Controls.Add(this.lblParcial);
            this.grpFiltros.Controls.Add(this.cbParcial);
            this.grpFiltros.Controls.Add(this.lblTipoCert);
            this.grpFiltros.Controls.Add(this.cbTipoCertificado);
            this.grpFiltros.Controls.Add(this.lblAsignaturas);
            this.grpFiltros.Controls.Add(this.lstAsignaturas);
            this.grpFiltros.Controls.Add(this.btnActualizar);
            this.grpFiltros.Controls.Add(this.btnDescargarCert);
            this.grpFiltros.Controls.Add(this.btnCambiarPassword);
            this.grpFiltros.Controls.Add(this.btnCerrarSesion);

            // ===== Columna derecha =====
            this.tableRight.Dock = DockStyle.Fill;
            this.tableRight.ColumnCount = 1;
            this.tableRight.RowCount = 2;
            this.tableRight.RowStyles.Add(new RowStyle(SizeType.Percent, 55F));
            this.tableRight.RowStyles.Add(new RowStyle(SizeType.Percent, 45F));
            this.tableRight.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            this.tableRight.Name = "tableRight";

            // Grupo Notas
            this.grpNotas.Text = "Calificaciones";
            this.grpNotas.Dock = DockStyle.Fill;
            this.grpNotas.Padding = new Padding(10);

            this.dgvNotas.Dock = DockStyle.Fill;
            this.dgvNotas.AllowUserToAddRows = false;
            this.dgvNotas.AllowUserToDeleteRows = false;
            this.dgvNotas.ReadOnly = true;
            this.dgvNotas.RowHeadersVisible = false;
            this.dgvNotas.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            this.dgvNotas.Name = "dgvNotas";

            this.lblPromedio.Text = "Promedio: 0.00/100";
            this.lblPromedio.Dock = DockStyle.Bottom;
            this.lblPromedio.AutoSize = true;
            this.lblPromedio.Padding = new Padding(0, 6, 0, 0);
            this.lblPromedio.Name = "lblPromedio";

            this.grpNotas.Controls.Add(this.dgvNotas);
            this.grpNotas.Controls.Add(this.lblPromedio);

            // Grupo Tareas
            this.grpTareas.Text = "Tareas";
            this.grpTareas.Dock = DockStyle.Fill;
            this.grpTareas.Padding = new Padding(10);

            this.dgvTareas.Dock = DockStyle.Fill;
            this.dgvTareas.AllowUserToAddRows = false;
            this.dgvTareas.AllowUserToDeleteRows = false;
            this.dgvTareas.ReadOnly = true;
            this.dgvTareas.RowHeadersVisible = false;
            this.dgvTareas.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            this.dgvTareas.Name = "dgvTareas";

            this.grpTareas.Controls.Add(this.dgvTareas);

            // Agregar grupos a la columna derecha
            this.tableRight.Controls.Add(this.grpNotas, 0, 0);
            this.tableRight.Controls.Add(this.grpTareas, 0, 1);

            // Agregar columnas a la tabla principal
            this.tableMain.Controls.Add(this.grpFiltros, 0, 0);
            this.tableMain.Controls.Add(this.tableRight, 1, 0);

            // ===== Form =====
            this.AutoScaleDimensions = new SizeF(7F, 15F);
            this.AutoScaleMode = AutoScaleMode.Font;
            this.ClientSize = new Size(900, 560);
            this.Controls.Add(this.tableMain);
            this.Controls.Add(this.pnlSaludo);
            this.Name = "Estudiante";
            this.Text = "Panel del Estudiante";

            ((System.ComponentModel.ISupportInitialize)(this.dgvNotas)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.dgvTareas)).BeginInit();
            this.ResumeLayout(false);
        }

        #endregion

        // Encabezado
        private Panel pnlSaludo;
        private Label lblSaludo;
        private Label lblTitulo; // por compatibilidad, se deja oculto

        // Layout principal
        private TableLayoutPanel tableMain;

        // Columna izquierda
        private GroupBox grpFiltros;
        private Label lblParcial;
        private ComboBox cbParcial;
        private Label lblTipoCert;
        private ComboBox cbTipoCertificado;
        private Label lblAsignaturas;
        private ListBox lstAsignaturas;
        private Button btnActualizar;
        private Button btnDescargarCert;
        private Button btnCambiarPassword;
        private Button btnCerrarSesion;

        // Columna derecha
        private TableLayoutPanel tableRight;
        private GroupBox grpNotas;
        private DataGridView dgvNotas;
        private Label lblPromedio;

        private GroupBox grpTareas;
        private DataGridView dgvTareas;
    }
}
