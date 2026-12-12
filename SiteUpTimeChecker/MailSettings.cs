using System;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace SiteUpTimeChecker
{
    public class MailConfiguration
    {
        public string Provider { get; set; }
        public string SmtpHost { get; set; }
        public int Port { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public string FromAddress { get; set; }
        public string ToAddress { get; set; }
    }

    internal static class MailSettingsStore
    {
        public static MailConfiguration Load(string path)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                var protectedBytes = File.ReadAllBytes(path);
                var clearBytes = ProtectedData.Unprotect(
                    protectedBytes, null, DataProtectionScope.CurrentUser);
                var serializer = new XmlSerializer(typeof(MailConfiguration));
                using (var stream = new MemoryStream(clearBytes))
                {
                    return (MailConfiguration)serializer.Deserialize(stream);
                }
            }
            catch
            {
                return null;
            }
        }

        public static void Save(string path, MailConfiguration configuration)
        {
            var serializer = new XmlSerializer(typeof(MailConfiguration));
            byte[] clearBytes;
            using (var stream = new MemoryStream())
            {
                serializer.Serialize(stream, configuration);
                clearBytes = stream.ToArray();
            }

            var protectedBytes = ProtectedData.Protect(
                clearBytes, null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, protectedBytes);
        }
    }

    internal static class MailSender
    {
        public static async Task SendAsync(
            MailConfiguration configuration, string subject, string body)
        {
            using (var message = new MailMessage(
                configuration.FromAddress, configuration.ToAddress, subject, body))
            using (var client = new SmtpClient(configuration.SmtpHost, configuration.Port))
            {
                client.EnableSsl = true;
                client.Credentials = new NetworkCredential(
                    configuration.Username, configuration.Password);
                await client.SendMailAsync(message);
            }
        }
    }

    internal sealed class MailSettingsDialog : Form
    {
        private readonly ComboBox providerComboBox;
        private readonly TextBox hostTextBox;
        private readonly TextBox portTextBox;
        private readonly TextBox usernameTextBox;
        private readonly TextBox passwordTextBox;
        private readonly TextBox fromTextBox;
        private readonly TextBox toTextBox;

        public MailConfiguration Settings { get; private set; }

        public MailSettingsDialog(MailConfiguration existingSettings)
        {
            Text = "Mail Settings";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new System.Drawing.Size(500, 365);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 2,
                RowCount = 10
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var i = 0; i < 8; i++)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

            providerComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill
            };
            providerComboBox.Items.AddRange(new object[] { "SMTP2GO", "Mailgun" });
            providerComboBox.SelectedItem = existingSettings != null &&
                existingSettings.Provider == "Mailgun" ? "Mailgun" : "SMTP2GO";

            hostTextBox = new TextBox { Dock = DockStyle.Fill };
            portTextBox = new TextBox { Dock = DockStyle.Fill };
            usernameTextBox = new TextBox { Dock = DockStyle.Fill };
            passwordTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                UseSystemPasswordChar = true
            };
            fromTextBox = new TextBox { Dock = DockStyle.Fill };
            toTextBox = new TextBox { Dock = DockStyle.Fill };

            AddRow(layout, 0, "Provider:", providerComboBox);
            AddRow(layout, 1, "SMTP host:", hostTextBox);
            AddRow(layout, 2, "Port:", portTextBox);
            AddRow(layout, 3, "Security:", new Label
            {
                Text = "STARTTLS (TLS required)",
                Dock = DockStyle.Fill,
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft
            });
            AddRow(layout, 4, "SMTP username:", usernameTextBox);
            AddRow(layout, 5, "SMTP password:", passwordTextBox);
            AddRow(layout, 6, "From address:", fromTextBox);
            AddRow(layout, 7, "To address:", toTextBox);

            if (existingSettings == null)
            {
                SetProviderDefaults();
            }
            else
            {
                hostTextBox.Text = existingSettings.SmtpHost;
                portTextBox.Text = existingSettings.Port.ToString();
                usernameTextBox.Text = existingSettings.Username;
                passwordTextBox.Text = existingSettings.Password;
                fromTextBox.Text = existingSettings.FromAddress;
                toTextBox.Text = existingSettings.ToAddress;
            }

            providerComboBox.SelectedIndexChanged += (sender, e) =>
            {
                SetProviderDefaults();
            };

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft
            };
            var saveButton = new Button { Text = "Save", AutoSize = true };
            var cancelButton = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            var testButton = new Button { Text = "Send Test Email", AutoSize = true };
            saveButton.Click += (sender, e) => SaveSettings();
            testButton.Click += async (sender, e) => await SendTestEmailAsync();
            buttons.Controls.Add(saveButton);
            buttons.Controls.Add(cancelButton);
            buttons.Controls.Add(testButton);
            layout.Controls.Add(buttons, 0, 9);
            layout.SetColumnSpan(buttons, 2);
            Controls.Add(layout);

            AcceptButton = saveButton;
            CancelButton = cancelButton;
        }

        private static void AddRow(TableLayoutPanel layout, int row, string label, Control control)
        {
            layout.Controls.Add(new Label
            {
                Text = label,
                Dock = DockStyle.Fill,
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft
            }, 0, row);
            layout.Controls.Add(control, 1, row);
        }

        private void SetProviderDefaults()
        {
            var isMailgun = providerComboBox.SelectedItem != null &&
                providerComboBox.SelectedItem.ToString() == "Mailgun";
            hostTextBox.Text = isMailgun ? "smtp.mailgun.org" : "mail.smtp2go.com";
            portTextBox.Text = "587";
        }

        private MailConfiguration CreateSettings()
        {
            int port;
            if (!int.TryParse(portTextBox.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                throw new ArgumentException("Enter a valid SMTP port (1–65535).");
            }

            var configuration = new MailConfiguration
            {
                Provider = providerComboBox.SelectedItem.ToString(),
                SmtpHost = hostTextBox.Text.Trim(),
                Port = port,
                Username = usernameTextBox.Text.Trim(),
                Password = passwordTextBox.Text,
                FromAddress = fromTextBox.Text.Trim(),
                ToAddress = toTextBox.Text.Trim()
            };

            if (string.IsNullOrWhiteSpace(configuration.SmtpHost) ||
                string.IsNullOrWhiteSpace(configuration.Username) ||
                string.IsNullOrWhiteSpace(configuration.Password))
            {
                throw new ArgumentException("SMTP host, username, and password are required.");
            }

            new MailAddress(configuration.FromAddress);
            new MailAddress(configuration.ToAddress);
            return configuration;
        }

        private void SaveSettings()
        {
            try
            {
                Settings = CreateSettings();
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Mail Settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async Task SendTestEmailAsync()
        {
            try
            {
                var configuration = CreateSettings();
                await MailSender.SendAsync(
                    configuration, "Website URL List test email", "Mail settings are working.");
                MessageBox.Show(this, "Test email sent successfully.", "Mail Settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Test email failed: " + ex.Message, "Mail Settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
