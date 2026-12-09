using System;
using System.Windows.Forms;
using System.IO;
using MaterialSkin.Controls;

namespace BarcodePrint.View
{
    public partial class LicenseForm : MaterialForm
    {
        public LicenseForm()
        {
            InitializeComponent();
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            LoadLicenseFile();
        }

        private void LoadLicenseFile()
        {
            try
            {
                string licensePath = Path.Combine(Application.StartupPath, "LICENSES.txt");
                if (File.Exists(licensePath))
                {
                    richTextBox_License.Text = File.ReadAllText(licensePath);
                }
                else
                {
                    richTextBox_License.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_774fe686"];
                }
            }
            catch (Exception ex)
            {
                richTextBox_License.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c110ef2e"], ex.Message);
            }
        }
    }
}
