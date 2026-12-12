using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SiteUpTimeChecker
{
    public partial class Form1 : Form
    {
        private const int MaxUrlCount = 50;
        private const string CompanyWebsiteUrl =
            "https://gulfstatesoftware.com/free-site-uptime-checkers-for-windows/";
        private NotifyIcon trayIcon;
        private readonly string urlsFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WindowsFormsApp2",
            "urls.txt");
        private readonly string mailSettingsFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WindowsFormsApp2",
            "mail-settings.bin");
        private readonly string lastCheckFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WindowsFormsApp2",
            "last-check.txt");
        private readonly HttpClient httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        private TextBox urlTextBox;
        private Button addButton;
        private Button removeButton;
        private ListView urlListView;
        private Label statusLabel;
        private Label lastCheckLabel;
        private Button mailSettingsButton;
        private ComboBox intervalComboBox;
        private System.Windows.Forms.Timer recheckTimer;
        private Image companyLogo;
        private bool isRechecking;
        private bool isAddingUrl;
        private MailConfiguration mailConfiguration;
        private readonly HashSet<string> unavailableUrls =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public Form1()
        {
            InitializeComponent();
            components = new Container();
            Text = "SiteUpTimeChecker";
            ClientSize = new Size(900, 420);
            MinimumSize = new Size(820, 360);

            InitializeUrlListControls();
            FormClosed += (sender, e) =>
            {
                if (companyLogo != null)
                {
                    companyLogo.Dispose();
                }
            };
            LoadSavedUrls();
            UpdateAddButtonState();
            LoadLastCheckTime();
            mailConfiguration = MailSettingsStore.Load(mailSettingsFilePath);

            recheckTimer = new System.Windows.Forms.Timer(components)
            {
                Interval = 60 * 1000
            };
            recheckTimer.Tick += async (sender, e) => await RecheckSavedUrlsAsync();
            recheckTimer.Start();

            var trayMenu = new ContextMenuStrip(components);
            trayMenu.Items.Add("Open", null, (sender, e) => RestoreFromTray());
            trayMenu.Items.Add("Exit", null, (sender, e) => Close());

            trayIcon = new NotifyIcon(components)
            {
                Icon = SystemIcons.Application,
                Text = Text,
                ContextMenuStrip = trayMenu
            };
            trayIcon.DoubleClick += (sender, e) => RestoreFromTray();
            Shown += async (sender, e) => await RecheckSavedUrlsAsync();

            Resize += (sender, e) =>
            {
                if (WindowState == FormWindowState.Minimized)
                {
                    Hide();
                    trayIcon.Visible = true;
                }
            };
        }

        private void InitializeUrlListControls()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(12)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

            var instructionLabel = new Label
            {
                Text = "Enter a website URL to check and add it to your list:",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var headerPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = Padding.Empty
            };
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            var brandPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Margin = Padding.Empty
            };
            var logoPictureBox = new PictureBox
            {
                Size = new Size(160, 54),
                SizeMode = PictureBoxSizeMode.Zoom,
                Cursor = Cursors.Hand,
                TabStop = true,
                AccessibleName = "Gulf State Software logo"
            };
            using (var stream = typeof(Form1).Assembly.GetManifestResourceStream(
                "SiteUpTimeChecker.gss.png"))
            {
                if (stream != null)
                {
                    using (var image = Image.FromStream(stream))
                    {
                        companyLogo = new Bitmap(image);
                    }
                }
            }
            logoPictureBox.Image = companyLogo;
            logoPictureBox.Click += (sender, e) => OpenCompanyWebsite();
            brandPanel.Controls.Add(logoPictureBox);
            headerPanel.Controls.Add(instructionLabel, 0, 0);
            headerPanel.Controls.Add(brandPanel, 2, 0);

            var intervalPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };
            var intervalLabel = new Label
            {
                Text = "Recheck saved URLs every:",
                AutoSize = true,
                Margin = new Padding(0, 5, 8, 0)
            };
            intervalComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 100
            };
            intervalComboBox.Items.AddRange(new object[]
            {
                "1 minute", "5 minutes", "10 minutes", "30 minutes", "60 minutes"
            });
            intervalComboBox.SelectedIndex = 0;
            intervalComboBox.SelectedIndexChanged += (sender, e) =>
            {
                if (recheckTimer != null)
                {
                    recheckTimer.Interval = (intervalComboBox.SelectedIndex == 0 ? 1 :
                        intervalComboBox.SelectedIndex == 1 ? 5 :
                        intervalComboBox.SelectedIndex == 2 ? 10 :
                        intervalComboBox.SelectedIndex == 3 ? 30 : 60) * 60 * 1000;
                }
            };
            intervalPanel.Controls.Add(intervalLabel);
            intervalPanel.Controls.Add(intervalComboBox);
            headerPanel.Controls.Add(intervalPanel, 1, 0);

            var entryPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1
            };
            entryPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            entryPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));

            urlTextBox = new TextBox { Dock = DockStyle.Fill };
            urlTextBox.KeyDown += async (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await AddUrlAsync();
                }
            };

            addButton = new Button { Text = "Add URL", Dock = DockStyle.Fill };
            addButton.Click += async (sender, e) => await AddUrlAsync();
            entryPanel.Controls.Add(urlTextBox, 0, 0);
            entryPanel.Controls.Add(addButton, 1, 0);

            urlListView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false,
                HideSelection = false
            };
            urlListView.Columns.Add("Website URL", 350);
            urlListView.Columns.Add("Status", 90);

            var actionsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft
            };
            removeButton = new Button { Text = "Remove selected", AutoSize = true };
            removeButton.Click += (sender, e) => RemoveSelectedUrl();
            mailSettingsButton = new Button { Text = "Mail Settings", AutoSize = true };
            mailSettingsButton.Click += (sender, e) => ConfigureMail();
            actionsPanel.Controls.Add(mailSettingsButton);
            actionsPanel.Controls.Add(removeButton);

            statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            lastCheckLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Last check: Never",
                TextAlign = ContentAlignment.MiddleLeft
            };

            layout.Controls.Add(headerPanel, 0, 0);
            layout.Controls.Add(entryPanel, 0, 1);
            layout.Controls.Add(urlListView, 0, 2);
            layout.Controls.Add(actionsPanel, 0, 3);
            layout.Controls.Add(statusLabel, 0, 4);
            layout.Controls.Add(lastCheckLabel, 0, 5);
            Controls.Add(layout);
        }

        private async Task RecheckSavedUrlsAsync()
        {
            if (isRechecking || urlListView.Items.Count == 0)
            {
                return;
            }

            isRechecking = true;
            var urls = urlListView.Items.Cast<ListViewItem>()
                .Select(item => item.Text)
                .ToArray();
            var availableCount = 0;
            var unavailableCount = 0;
            var statusChanges = new List<KeyValuePair<string, string>>();

            try
            {
                foreach (var url in urls)
                {
                    SetUrlStatus(url, "Checking...");
                    var isAvailable = false;
                    try
                    {
                        using (var response = await httpClient.GetAsync(
                            url, HttpCompletionOption.ResponseHeadersRead))
                        {
                            isAvailable = response.IsSuccessStatusCode;
                        }
                    }
                    catch (TaskCanceledException)
                    {
                    }
                    catch (HttpRequestException)
                    {
                    }

                    if (isAvailable)
                    {
                        availableCount++;
                        if (unavailableUrls.Remove(url))
                        {
                            statusChanges.Add(new KeyValuePair<string, string>(url, "OK"));
                        }
                        SetUrlStatus(url, "OK");
                    }
                    else
                    {
                        unavailableCount++;
                        SetUrlStatus(url, "Down");
                        if (unavailableUrls.Add(url))
                        {
                            statusChanges.Add(new KeyValuePair<string, string>(url, "Down"));
                        }
                    }
                }

                RecordLastCheckTime();
                statusLabel.Text = string.Format(
                    "Automatic check complete: {0} available, {1} unavailable.",
                    availableCount,
                    unavailableCount);

                if (statusChanges.Count > 0)
                {
                    if (mailConfiguration == null)
                    {
                        statusLabel.Text += " Configure mail to receive status-change alerts.";
                    }
                    else
                    {
                        var sentCount = 0;
                        foreach (var change in statusChanges)
                        {
                            try
                            {
                                var subject = string.Format("{0} - {1}", change.Key, change.Value);
                                var body = string.Format("{0} is now {1}.", change.Key, change.Value);
                                await MailSender.SendAsync(mailConfiguration, subject, body);
                                sentCount++;
                            }
                            catch (Exception ex)
                            {
                                statusLabel.Text += " Email alert failed: " + ex.Message;
                            }
                        }

                        if (sentCount > 0)
                        {
                            statusLabel.Text += string.Format(" Sent {0} status-change email(s).", sentCount);
                        }
                    }
                }
            }
            finally
            {
                isRechecking = false;
            }
        }

        private void LoadLastCheckTime()
        {
            lastCheckLabel.Text = "Last check: Never";
            try
            {
                if (!File.Exists(lastCheckFilePath))
                {
                    return;
                }

                DateTime lastCheckedAt;
                if (DateTime.TryParse(
                    File.ReadAllText(lastCheckFilePath),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out lastCheckedAt))
                {
                    lastCheckLabel.Text = "Last check: " + lastCheckedAt.ToLocalTime().ToString(
                        "yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void RecordLastCheckTime()
        {
            var lastCheckedAt = DateTime.UtcNow;
            lastCheckLabel.Text = "Last check: " + lastCheckedAt.ToLocalTime().ToString(
                "yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(lastCheckFilePath));
                File.WriteAllText(
                    lastCheckFilePath,
                    lastCheckedAt.ToString("o", CultureInfo.InvariantCulture));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void OpenCompanyWebsite()
        {
            try
            {
                Process.Start(new ProcessStartInfo(CompanyWebsiteUrl)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open the website: " + ex.Message,
                    "Gulf State Software", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ConfigureMail()
        {
            using (var dialog = new MailSettingsDialog(mailConfiguration))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    MailSettingsStore.Save(mailSettingsFilePath, dialog.Settings);
                    mailConfiguration = dialog.Settings;
                    statusLabel.Text = "Mail settings saved.";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Could not securely save the mail settings: " + ex.Message,
                        "Mail Settings",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private async Task AddUrlAsync()
        {
            if (isAddingUrl)
            {
                return;
            }

            var enteredUrl = urlTextBox.Text.Trim();
            if (!Uri.TryCreate(enteredUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                statusLabel.Text = "Enter a complete HTTP or HTTPS URL.";
                return;
            }

            var normalizedUrl = uri.AbsoluteUri;
            if (urlListView.Items.Cast<ListViewItem>().Any(item =>
                string.Equals(item.Text, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
            {
                statusLabel.Text = "That URL is already in the list.";
                return;
            }

            if (urlListView.Items.Count >= MaxUrlCount)
            {
                statusLabel.Text = "The list is limited to 50 URLs. Remove one before adding another.";
                UpdateAddButtonState();
                return;
            }

            isAddingUrl = true;
            UpdateAddButtonState();
            statusLabel.Text = "Checking website...";

            try
            {
                using (var response = await httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        statusLabel.Text = string.Format(
                            "Website responded with HTTP {0}; URL was not added.",
                            (int)response.StatusCode);
                        return;
                    }
                }

                var listItem = CreateUrlListItem(normalizedUrl, "OK");
                urlListView.Items.Add(listItem);
                urlTextBox.Clear();
                UpdateAddButtonState();
                statusLabel.Text = SaveUrls()
                    ? "Website responded successfully and was added."
                    : "Added for this session, but the list could not be saved.";
            }
            catch (TaskCanceledException)
            {
                statusLabel.Text = "The website check timed out; URL was not added.";
            }
            catch (HttpRequestException)
            {
                statusLabel.Text = "Could not reach that website; URL was not added.";
            }
            finally
            {
                isAddingUrl = false;
                UpdateAddButtonState();
            }
        }

        private void LoadSavedUrls()
        {
            if (!File.Exists(urlsFilePath))
            {
                return;
            }

            try
            {
                foreach (var savedUrl in File.ReadAllLines(urlsFilePath))
                {
                    if (Uri.TryCreate(savedUrl, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                    {
                        var normalizedUrl = uri.AbsoluteUri;
                        if (!urlListView.Items.Cast<ListViewItem>().Any(item =>
                            string.Equals(item.Text, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
                        {
                            if (urlListView.Items.Count >= MaxUrlCount)
                            {
                                statusLabel.Text = "Only the first 50 saved URLs were loaded; the list limit is 50.";
                                break;
                            }

                            urlListView.Items.Add(CreateUrlListItem(normalizedUrl, "Not checked"));
                        }
                    }
                }
            }
            catch (IOException)
            {
                statusLabel.Text = "Could not load the saved URL list.";
            }
            catch (UnauthorizedAccessException)
            {
                statusLabel.Text = "Could not access the saved URL list.";
            }

            UpdateAddButtonState();
        }

        private void UpdateAddButtonState()
        {
            addButton.Enabled = !isAddingUrl && urlListView.Items.Count < MaxUrlCount;
        }

        private static ListViewItem CreateUrlListItem(string url, string status)
        {
            var item = new ListViewItem(url);
            item.SubItems.Add(status);
            item.UseItemStyleForSubItems = false;
            item.SubItems[1].ForeColor = status == "OK"
                ? Color.ForestGreen
                : status == "Down" ? Color.Firebrick : Color.DimGray;
            return item;
        }

        private void SetUrlStatus(string url, string status)
        {
            foreach (ListViewItem item in urlListView.Items)
            {
                if (string.Equals(item.Text, url, StringComparison.OrdinalIgnoreCase))
                {
                    item.SubItems[1].Text = status;
                    item.SubItems[1].ForeColor = status == "OK"
                        ? Color.ForestGreen
                        : status == "Down" ? Color.Firebrick : Color.DimGray;
                    return;
                }
            }
        }

        private bool SaveUrls()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(urlsFilePath));
                File.WriteAllLines(urlsFilePath, urlListView.Items.Cast<ListViewItem>()
                    .Select(item => item.Text));
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void RemoveSelectedUrl()
        {
            if (urlListView.SelectedItems.Count == 0)
            {
                statusLabel.Text = "Select a URL to remove.";
                return;
            }

            var selectedItem = urlListView.SelectedItems[0];
            unavailableUrls.Remove(selectedItem.Text);
            urlListView.Items.Remove(selectedItem);
            UpdateAddButtonState();
            statusLabel.Text = SaveUrls()
                ? "URL removed."
                : "URL removed for this session, but the list could not be saved.";
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            trayIcon.Visible = false;
            Activate();
        }

        private void Form1_Load(object sender, EventArgs e)
        {

        }
    }
}
