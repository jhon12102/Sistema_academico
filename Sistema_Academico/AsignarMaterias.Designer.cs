using System.Windows.Forms;

namespace Sistema_Academico
{
    partial class AsignarMaterias
    {
        private System.ComponentModel.IContainer components = null;
        private Label lblTitulo;
        private CheckedListBox clbMaterias;
        private Button btnAsignar;
        private Button btnCancelar;
        private TextBox txtBuscar;
        private Label lblBuscar;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            lblTitulo = new Label();
            clbMaterias = new CheckedListBox();
            btnAsignar = new Button();
            btnCancelar = new Button();
            txtBuscar = new TextBox();
            lblBuscar = new Label();
            SuspendLayout();
            // 
            // lblTitulo
            // 
            lblTitulo.Location = new Point(12, 9);
            lblTitulo.Name = "lblTitulo";
            lblTitulo.Size = new Size(560, 18);
            lblTitulo.TabIndex = 0;
            lblTitulo.Text = "Selecciona una o varias asignaturas:";
            // 
            // clbMaterias
            // 
            clbMaterias.CheckOnClick = true;
            clbMaterias.FormattingEnabled = true;
            clbMaterias.Location = new Point(12, 59);
            clbMaterias.Name = "clbMaterias";
            clbMaterias.Size = new Size(560, 364);
            clbMaterias.TabIndex = 2;
            // 
            // btnAsignar
            // 
            btnAsignar.Location = new Point(386, 434);
            btnAsignar.Name = "btnAsignar";
            btnAsignar.Size = new Size(90, 28);
            btnAsignar.TabIndex = 3;
            btnAsignar.Text = "Asignar";
            btnAsignar.UseVisualStyleBackColor = true;
            // 
            // btnCancelar
            // 
            btnCancelar.Location = new Point(482, 434);
            btnCancelar.Name = "btnCancelar";
            btnCancelar.Size = new Size(90, 28);
            btnCancelar.TabIndex = 4;
            btnCancelar.Text = "Cancelar";
            btnCancelar.UseVisualStyleBackColor = true;
            // 
            // txtBuscar
            // 
            txtBuscar.Location = new Point(61, 33);
            txtBuscar.Name = "txtBuscar";
            txtBuscar.Size = new Size(511, 23);
            txtBuscar.TabIndex = 1;
            // 
            // lblBuscar
            // 
            lblBuscar.AutoSize = true;
            lblBuscar.Location = new Point(12, 37);
            lblBuscar.Name = "lblBuscar";
            lblBuscar.Size = new Size(45, 15);
            lblBuscar.TabIndex = 5;
            lblBuscar.Text = "Buscar:";
            // 
            // AsignarMaterias
            // 
            AcceptButton = btnAsignar;
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = btnCancelar;
            ClientSize = new Size(584, 474);
            Controls.Add(lblBuscar);
            Controls.Add(txtBuscar);
            Controls.Add(btnCancelar);
            Controls.Add(btnAsignar);
            Controls.Add(clbMaterias);
            Controls.Add(lblTitulo);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "AsignarMaterias";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Asignar Materias";
            Load += AsignarMaterias_Load_1;
            ResumeLayout(false);
            PerformLayout();
        }
    }
}