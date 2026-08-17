using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace FriendAgentDesktop
{
    internal sealed class ChatTurn
    {
        public string Role { get; set; }
        public string Content { get; set; }
    }

    internal sealed class PetReminder
    {
        public DateTime DueAt { get; set; }
        public string Message { get; set; }
    }

    internal sealed class ReminderRecord
    {
        public string DueAt { get; set; }
        public string Message { get; set; }
    }

    internal sealed class AgentSettingsRecord
    {
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public string City { get; set; }
        public string ApiKey { get; set; }
        public string AgentNickname { get; set; }
        public string UserNickname { get; set; }
        public string PersonaPrompt { get; set; }
        public bool ProactiveEnabled { get; set; }
        public int ProactiveMinutes { get; set; }
        public int BubbleIntervalSeconds { get; set; }
    }

    internal sealed class AgentSettings
    {
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public string City { get; set; }
        public string ApiKey { get; set; }
        public string AgentNickname { get; set; }
        public string UserNickname { get; set; }
        public string PersonaPrompt { get; set; }
        public bool ProactiveEnabled { get; set; }
        public int ProactiveMinutes { get; set; }
        public int BubbleIntervalSeconds { get; set; }

        public bool HasApiKey
        {
            get { return !string.IsNullOrWhiteSpace(ApiKey); }
        }
    }

    internal static class AgentSettingsStore
    {
        private const string SettingsFileName = "agent-settings.dat";
        private const string RemindersFileName = "agent-reminders.dat";

        public static AgentSettings Load()
        {
            AgentSettings settings = new AgentSettings
            {
                BaseUrl = "https://api.deepseek.com",
                Model = "deepseek-v4-flash",
                City = "上海",
                AgentNickname = "小柚",
                UserNickname = "你",
                PersonaPrompt = "你是住在 Windows 桌面上的智能伙伴。你温柔、活泼、有分寸，会陪用户工作，也会提醒休息。",
                ProactiveEnabled = true,
                ProactiveMinutes = 20,
                BubbleIntervalSeconds = 12
            };

            foreach (string path in GetCandidatePaths(SettingsFileName))
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    byte[] encrypted = File.ReadAllBytes(path);
                    byte[] clear = ProtectedData.Unprotect(encrypted, null,
                        DataProtectionScope.CurrentUser);
                    AgentSettingsRecord record = NewSerializer().Deserialize<AgentSettingsRecord>(
                        Encoding.UTF8.GetString(clear));
                    if (record != null)
                    {
                        settings.BaseUrl = string.IsNullOrWhiteSpace(record.BaseUrl)
                            ? settings.BaseUrl : record.BaseUrl;
                        settings.Model = string.IsNullOrWhiteSpace(record.Model)
                            ? settings.Model : record.Model;
                        settings.City = string.IsNullOrWhiteSpace(record.City)
                            ? settings.City : record.City;
                        settings.ApiKey = record.ApiKey;
                        settings.AgentNickname = string.IsNullOrWhiteSpace(record.AgentNickname)
                            ? settings.AgentNickname : record.AgentNickname;
                        settings.UserNickname = string.IsNullOrWhiteSpace(record.UserNickname)
                            ? settings.UserNickname : record.UserNickname;
                        settings.PersonaPrompt = string.IsNullOrWhiteSpace(record.PersonaPrompt)
                            ? settings.PersonaPrompt : record.PersonaPrompt;
                        settings.ProactiveEnabled = record.ProactiveEnabled;
                        settings.ProactiveMinutes = Math.Max(5,
                            Math.Min(180, record.ProactiveMinutes <= 0 ? 20 : record.ProactiveMinutes));
                        settings.BubbleIntervalSeconds = Math.Max(5,
                            Math.Min(600, record.BubbleIntervalSeconds <= 0
                                ? 12 : record.BubbleIntervalSeconds));
                        return settings;
                    }
                }
                catch (Exception ex)
                {
                    PetLog.Write("Could not load Agent settings: " + ex.GetType().Name);
                }
            }

            return settings;
        }

        public static void Save(AgentSettings settings, string replacementApiKey)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            string apiKey = !string.IsNullOrWhiteSpace(replacementApiKey)
                ? replacementApiKey.Trim()
                : settings.ApiKey;
            AgentSettingsRecord record = new AgentSettingsRecord
            {
                BaseUrl = settings.BaseUrl ?? "https://api.deepseek.com",
                Model = settings.Model ?? "deepseek-v4-flash",
                City = settings.City ?? "上海",
                ApiKey = apiKey,
                AgentNickname = settings.AgentNickname,
                UserNickname = settings.UserNickname,
                PersonaPrompt = settings.PersonaPrompt,
                ProactiveEnabled = settings.ProactiveEnabled,
                ProactiveMinutes = settings.ProactiveMinutes,
                BubbleIntervalSeconds = settings.BubbleIntervalSeconds
            };
            byte[] clearBytes = Encoding.UTF8.GetBytes(NewSerializer().Serialize(record));
            byte[] encryptedBytes = ProtectedData.Protect(clearBytes, null,
                DataProtectionScope.CurrentUser);
            Exception lastError;
            if (!TryWriteProtectedFile(SettingsFileName, encryptedBytes, out lastError))
            {
                throw new InvalidOperationException("无法保存 AI 设置。", lastError);
            }
        }

        public static bool ImportEnvironmentKeyIfMissing()
        {
            AgentSettings current = Load();
            if (current.HasApiKey)
            {
                return false;
            }

            string environmentKey = Environment.GetEnvironmentVariable("FRIEND_AGENT_API_KEY");
            if (string.IsNullOrWhiteSpace(environmentKey))
            {
                environmentKey = Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY");
            }
            if (string.IsNullOrWhiteSpace(environmentKey))
            {
                return false;
            }

            try
            {
                Save(current, environmentKey);
                Environment.SetEnvironmentVariable("FRIEND_AGENT_API_KEY", null,
                    EnvironmentVariableTarget.Process);
                Environment.SetEnvironmentVariable("DEEPSEEK_API_KEY", null,
                    EnvironmentVariableTarget.Process);
                return true;
            }
            catch (Exception ex)
            {
                PetLog.Write("Could not import environment key: " + ex.GetType().Name);
                return false;
            }
        }

        public static List<PetReminder> LoadReminders()
        {
            List<PetReminder> reminders = new List<PetReminder>();
            foreach (string path in GetCandidatePaths(RemindersFileName))
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    byte[] encrypted = File.ReadAllBytes(path);
                    byte[] clear = ProtectedData.Unprotect(encrypted, null,
                        DataProtectionScope.CurrentUser);
                    ReminderRecord[] records = NewSerializer().Deserialize<ReminderRecord[]>(
                        Encoding.UTF8.GetString(clear));
                    if (records == null) return reminders;
                    foreach (ReminderRecord record in records)
                    {
                        DateTime due;
                        if (record != null && DateTime.TryParse(record.DueAt,
                            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out due) &&
                            !string.IsNullOrWhiteSpace(record.Message))
                        {
                            reminders.Add(new PetReminder { DueAt = due, Message = record.Message });
                        }
                    }
                    return reminders;
                }
                catch (Exception ex)
                {
                    PetLog.Write("Could not load reminders: " + ex.GetType().Name);
                }
            }

            return reminders;
        }

        public static void SaveReminders(IEnumerable<PetReminder> reminders)
        {
            try
            {
                List<ReminderRecord> records = reminders.Select(delegate(PetReminder reminder)
                {
                    return new ReminderRecord
                    {
                        DueAt = reminder.DueAt.ToString("o", CultureInfo.InvariantCulture),
                        Message = reminder.Message
                    };
                }).ToList();

                byte[] clear = Encoding.UTF8.GetBytes(NewSerializer().Serialize(records));
                byte[] encrypted = ProtectedData.Protect(clear, null,
                    DataProtectionScope.CurrentUser);
                Exception lastError;
                if (!TryWriteProtectedFile(RemindersFileName, encrypted, out lastError))
                {
                    throw lastError ?? new IOException("无法保存提醒数据。");
                }
            }
            catch (Exception ex)
            {
                PetLog.Write("Could not save reminders: " + ex.GetType().Name);
            }
        }

        private static JavaScriptSerializer NewSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
        }

        private static IEnumerable<string> GetCandidatePaths(string fileName)
        {
            string localData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localData))
            {
                yield return Path.Combine(localData, "FriendAgentDesktop", fileName);
            }
            yield return Path.Combine(Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location), fileName);
        }

        private static bool TryWriteProtectedFile(string fileName, byte[] data,
            out Exception lastError)
        {
            lastError = null;
            foreach (string path in GetCandidatePaths(fileName))
            {
                try
                {
                    string directory = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }
                    File.WriteAllBytes(path, data);
                    return true;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }
            return false;
        }
    }

    internal sealed class AiSettingsWindow : Window
    {
        private readonly AgentSettings _original;
        private readonly TextBox _baseUrl;
        private readonly TextBox _model;
        private readonly TextBox _city;
        private readonly TextBox _agentNickname;
        private readonly TextBox _userNickname;
        private readonly TextBox _personaPrompt;
        private readonly PasswordBox _apiKey;
        private readonly CheckBox _proactive;
        private readonly TextBox _proactiveMinutes;
        private readonly TextBox _bubbleIntervalSeconds;

        public AgentSettings SavedSettings { get; private set; }

        public AiSettingsWindow(AgentSettings settings)
        {
            _original = settings;
            Title = "桌宠 Agent 设置";
            Width = 430;
            Height = 650;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            Background = new SolidColorBrush(Color.FromRgb(250, 252, 248));
            FontFamily = new FontFamily("Microsoft YaHei UI");

            StackPanel panel = new StackPanel { Margin = new Thickness(24) };
            panel.Children.Add(NewHeading("OpenAI-compatible LLM Agent"));
            panel.Children.Add(NewHint("密钥只在当前 Windows 用户下加密保存，不会写入 EXE 或日志。"));

            panel.Children.Add(NewLabel("API 地址"));
            _baseUrl = NewTextBox(settings.BaseUrl);
            panel.Children.Add(_baseUrl);

            panel.Children.Add(NewLabel("模型"));
            _model = NewTextBox(settings.Model);
            panel.Children.Add(_model);

            panel.Children.Add(NewLabel("默认天气城市"));
            _city = NewTextBox(settings.City);
            panel.Children.Add(_city);

            Grid nicknameRow = new Grid();
            nicknameRow.ColumnDefinitions.Add(new ColumnDefinition());
            nicknameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            nicknameRow.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel agentNamePanel = new StackPanel();
            agentNamePanel.Children.Add(NewLabel("她的昵称"));
            _agentNickname = NewTextBox(settings.AgentNickname);
            agentNamePanel.Children.Add(_agentNickname);
            StackPanel userNamePanel = new StackPanel();
            userNamePanel.Children.Add(NewLabel("我的昵称"));
            _userNickname = NewTextBox(settings.UserNickname);
            userNamePanel.Children.Add(_userNickname);
            Grid.SetColumn(agentNamePanel, 0);
            Grid.SetColumn(userNamePanel, 2);
            nicknameRow.Children.Add(agentNamePanel);
            nicknameRow.Children.Add(userNamePanel);
            panel.Children.Add(nicknameRow);

            panel.Children.Add(NewLabel("人物性格与角色定义"));
            _personaPrompt = NewTextBox(settings.PersonaPrompt);
            _personaPrompt.Height = 70;
            _personaPrompt.AcceptsReturn = true;
            _personaPrompt.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(_personaPrompt);

            panel.Children.Add(NewLabel(settings.HasApiKey
                ? "API 密钥（已保存；留空则保持不变）"
                : "API 密钥"));
            _apiKey = new PasswordBox
            {
                Height = 31,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 3, 0, 8)
            };
            panel.Children.Add(_apiKey);

            StackPanel proactiveRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 4)
            };
            _proactive = new CheckBox
            {
                Content = "允许 AI 主动搭话",
                IsChecked = settings.ProactiveEnabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            proactiveRow.Children.Add(_proactive);
            proactiveRow.Children.Add(new TextBlock
            {
                Text = "  间隔（分钟）",
                Margin = new Thickness(14, 1, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            _proactiveMinutes = NewTextBox(settings.ProactiveMinutes.ToString(
                CultureInfo.InvariantCulture));
            _proactiveMinutes.Width = 58;
            _proactiveMinutes.Margin = new Thickness(0);
            proactiveRow.Children.Add(_proactiveMinutes);
            panel.Children.Add(proactiveRow);

            StackPanel bubbleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 7, 0, 4)
            };
            bubbleRow.Children.Add(new TextBlock
            {
                Text = "自动气泡轮播间隔（秒）",
                VerticalAlignment = VerticalAlignment.Center
            });
            _bubbleIntervalSeconds = NewTextBox(settings.BubbleIntervalSeconds.ToString(
                CultureInfo.InvariantCulture));
            _bubbleIntervalSeconds.Width = 68;
            _bubbleIntervalSeconds.Margin = new Thickness(10, 0, 0, 0);
            bubbleRow.Children.Add(_bubbleIntervalSeconds);
            panel.Children.Add(bubbleRow);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0)
            };
            Button cancel = NewButton("取消");
            cancel.Click += delegate { DialogResult = false; };
            Button save = NewButton("保存");
            save.Margin = new Thickness(10, 0, 0, 0);
            save.IsDefault = true;
            save.Click += SaveClicked;
            buttons.Children.Add(cancel);
            buttons.Children.Add(save);
            panel.Children.Add(buttons);

            Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = panel
            };
        }

        private void SaveClicked(object sender, RoutedEventArgs e)
        {
            Uri baseUri;
            int minutes;
            int bubbleSeconds;
            if (!Uri.TryCreate(_baseUrl.Text.Trim(), UriKind.Absolute, out baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps)
            {
                MessageBox.Show(this, "API 地址必须是有效的 HTTPS 地址。", "Agent 设置",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(_model.Text))
            {
                MessageBox.Show(this, "请填写模型名称。", "Agent 设置",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!_original.HasApiKey && string.IsNullOrWhiteSpace(_apiKey.Password))
            {
                MessageBox.Show(this, "请填写 LLM API 密钥。", "Agent 设置",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string newBaseUrl = _baseUrl.Text.Trim().TrimEnd('/');
            string oldBaseUrl = (_original.BaseUrl ?? string.Empty).Trim().TrimEnd('/');
            if (_original.HasApiKey && string.IsNullOrWhiteSpace(_apiKey.Password) &&
                !string.Equals(newBaseUrl, oldBaseUrl, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this,
                    "更换 API 地址时必须重新输入该服务对应的密钥，防止旧密钥被发送到其它服务。",
                    "Agent 设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(_proactiveMinutes.Text, out minutes) || minutes < 5 || minutes > 180)
            {
                MessageBox.Show(this, "主动搭话间隔请输入 5–180 分钟。", "Agent 设置",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(_bubbleIntervalSeconds.Text, out bubbleSeconds) ||
                bubbleSeconds < 5 || bubbleSeconds > 600)
            {
                MessageBox.Show(this, "气泡轮播间隔请输入 5–600 秒。", "Agent 设置",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            AgentSettings updated = new AgentSettings
            {
                BaseUrl = newBaseUrl,
                Model = _model.Text.Trim(),
                City = string.IsNullOrWhiteSpace(_city.Text) ? "上海" : _city.Text.Trim(),
                AgentNickname = string.IsNullOrWhiteSpace(_agentNickname.Text)
                    ? "小柚" : _agentNickname.Text.Trim(),
                UserNickname = string.IsNullOrWhiteSpace(_userNickname.Text)
                    ? "你" : _userNickname.Text.Trim(),
                PersonaPrompt = string.IsNullOrWhiteSpace(_personaPrompt.Text)
                    ? _original.PersonaPrompt
                    : _personaPrompt.Text.Trim(),
                ProactiveEnabled = _proactive.IsChecked == true,
                ProactiveMinutes = minutes,
                BubbleIntervalSeconds = bubbleSeconds,
                ApiKey = _original.ApiKey
            };

            try
            {
                AgentSettingsStore.Save(updated, _apiKey.Password);
                SavedSettings = AgentSettingsStore.Load();
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法保存设置：" + ex.Message, "Agent 设置",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static TextBlock NewHeading(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 21,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(45, 80, 77)),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private static TextBlock NewHint(string text)
        {
            return new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 111, 111)),
                Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private static TextBlock NewLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Margin = new Thickness(0, 5, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(62, 71, 75))
            };
        }

        private static TextBox NewTextBox(string value)
        {
            return new TextBox
            {
                Text = value ?? string.Empty,
                Height = 31,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 3, 0, 5)
            };
        }

        private static Button NewButton(string text)
        {
            return new Button
            {
                Content = text,
                MinWidth = 76,
                Height = 32,
                Padding = new Thickness(12, 4, 12, 4)
            };
        }
    }

    internal sealed class OpenAiCompatibleAgent
    {
        private readonly JavaScriptSerializer _json;
        private readonly Func<double, string, string> _scheduleReminder;

        public OpenAiCompatibleAgent(Func<double, string, string> scheduleReminder)
        {
            _scheduleReminder = scheduleReminder;
            _json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public async Task<string> ChatAsync(string userMessage, IList<ChatTurn> history)
        {
            AgentSettings settings = AgentSettingsStore.Load();
            if (!settings.HasApiKey)
            {
                throw new InvalidOperationException("还没有配置 LLM API 密钥。请先打开 AI 设置。");
            }

            List<Dictionary<string, object>> messages = BuildMessages(userMessage, history, settings);
            Dictionary<string, object> first = await SendAsync(settings, messages, true)
                .ConfigureAwait(false);
            Dictionary<string, object> assistant = ExtractMessage(first);
            object toolCallsValue;
            if (assistant.TryGetValue("tool_calls", out toolCallsValue) && toolCallsValue != null)
            {
                List<object> toolCalls = ToObjectList(toolCallsValue);
                if (toolCalls.Count > 0)
                {
                    Dictionary<string, object> assistantForHistory = new Dictionary<string, object>();
                    assistantForHistory["role"] = "assistant";
                    assistantForHistory["content"] = GetString(assistant, "content");
                    assistantForHistory["tool_calls"] = toolCallsValue;
                    messages.Add(assistantForHistory);

                    foreach (object callValue in toolCalls)
                    {
                        Dictionary<string, object> call = AsDictionary(callValue);
                        Dictionary<string, object> function = AsDictionary(call["function"]);
                        string result = await ExecuteToolAsync(GetString(function, "name"),
                            GetString(function, "arguments"), settings).ConfigureAwait(false);
                        messages.Add(new Dictionary<string, object>
                        {
                            { "role", "tool" },
                            { "tool_call_id", GetString(call, "id") },
                            { "content", result }
                        });
                    }

                    Dictionary<string, object> second = await SendAsync(settings, messages, true)
                        .ConfigureAwait(false);
                    assistant = ExtractMessage(second);
                }
            }

            string content = GetString(assistant, "content");
            return string.IsNullOrWhiteSpace(content)
                ? "我刚才走神了一下，再问我一次好吗？"
                : NormalizeForBubble(content);
        }

        private List<Dictionary<string, object>> BuildMessages(string userMessage,
            IList<ChatTurn> history, AgentSettings settings)
        {
            string systemPrompt =
                "你的昵称是“" + settings.AgentNickname + "”，用户希望你称呼他或她为“" +
                settings.UserNickname + "”。" + settings.PersonaPrompt + "当前本地时间：" +
                DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) +
                "。默认天气城市：" + settings.City + "。" +
                "回答必须适合桌面聊天气泡：中文为主，通常 1 到 3 句，不用 Markdown，" +
                "不要输出长列表。用户问实时天气时必须调用 get_weather，不能凭空猜测。" +
                "用户要求稍后提醒时必须调用 set_reminder；如果用户给出具体钟点，" +
                "根据当前本地时间换算为分钟。不要声称完成工具范围之外的现实操作。";

            List<Dictionary<string, object>> messages = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object>
                {
                    { "role", "system" },
                    { "content", systemPrompt }
                }
            };

            if (history != null)
            {
                foreach (ChatTurn turn in history.Skip(Math.Max(0, history.Count - 12)))
                {
                    if (turn != null && !string.IsNullOrWhiteSpace(turn.Content))
                    {
                        messages.Add(new Dictionary<string, object>
                        {
                            { "role", turn.Role },
                            { "content", turn.Content }
                        });
                    }
                }
            }

            messages.Add(new Dictionary<string, object>
            {
                { "role", "user" },
                { "content", userMessage }
            });
            return messages;
        }

        private async Task<Dictionary<string, object>> SendAsync(AgentSettings settings,
            List<Dictionary<string, object>> messages, bool includeTools)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { "model", settings.Model },
                { "messages", messages },
                { "stream", false },
                { "max_tokens", 320 },
                { "temperature", 0.85 },
                { "thinking", new Dictionary<string, object> { { "type", "disabled" } } }
            };
            if (includeTools)
            {
                payload["tools"] = BuildTools();
                payload["tool_choice"] = "auto";
            }

            string endpoint = settings.BaseUrl.TrimEnd('/') + "/chat/completions";
            using (HttpClient client = CreateHttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(55);
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", settings.ApiKey);
                using (StringContent body = new StringContent(_json.Serialize(payload),
                    Encoding.UTF8, "application/json"))
                using (HttpResponseMessage response = await client.PostAsync(endpoint, body)
                    .ConfigureAwait(false))
                {
                    string responseText = await response.Content.ReadAsStringAsync()
                        .ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException("LLM 请求失败（" +
                            (int)response.StatusCode + "）：" + ExtractError(responseText));
                    }

                    return AsDictionary(_json.DeserializeObject(responseText));
                }
            }
        }

        private object[] BuildTools()
        {
            return new object[]
            {
                new Dictionary<string, object>
                {
                    { "type", "function" },
                    { "function", new Dictionary<string, object>
                        {
                            { "name", "get_weather" },
                            { "description", "查询指定城市的实时天气和今日预报" },
                            { "parameters", new Dictionary<string, object>
                                {
                                    { "type", "object" },
                                    { "properties", new Dictionary<string, object>
                                        {
                                            { "city", new Dictionary<string, object>
                                                {
                                                    { "type", "string" },
                                                    { "description", "城市名称，例如上海、北京或杭州" }
                                                }
                                            }
                                        }
                                    },
                                    { "required", new[] { "city" } }
                                }
                            }
                        }
                    }
                },
                new Dictionary<string, object>
                {
                    { "type", "function" },
                    { "function", new Dictionary<string, object>
                        {
                            { "name", "set_reminder" },
                            { "description", "在若干分钟后提醒用户一件事" },
                            { "parameters", new Dictionary<string, object>
                                {
                                    { "type", "object" },
                                    { "properties", new Dictionary<string, object>
                                        {
                                            { "minutes", new Dictionary<string, object>
                                                {
                                                    { "type", "number" },
                                                    { "description", "从现在起多少分钟后提醒，范围 1 到 10080" }
                                                }
                                            },
                                            { "message", new Dictionary<string, object>
                                                {
                                                    { "type", "string" },
                                                    { "description", "提醒内容" }
                                                }
                                            }
                                        }
                                    },
                                    { "required", new[] { "minutes", "message" } }
                                }
                            }
                        }
                    }
                }
            };
        }

        private async Task<string> ExecuteToolAsync(string name, string arguments,
            AgentSettings settings)
        {
            Dictionary<string, object> values;
            try
            {
                values = string.IsNullOrWhiteSpace(arguments)
                    ? new Dictionary<string, object>()
                    : AsDictionary(_json.DeserializeObject(arguments));
            }
            catch
            {
                values = new Dictionary<string, object>();
            }

            if (string.Equals(name, "get_weather", StringComparison.Ordinal))
            {
                string city = GetString(values, "city");
                if (string.IsNullOrWhiteSpace(city))
                {
                    city = settings.City;
                }
                return await WeatherService.GetWeatherAsync(city).ConfigureAwait(false);
            }

            if (string.Equals(name, "set_reminder", StringComparison.Ordinal))
            {
                double minutes = GetDouble(values, "minutes", 1.0);
                string message = GetString(values, "message");
                return _scheduleReminder(minutes, string.IsNullOrWhiteSpace(message)
                    ? "记得处理刚才说的事情"
                    : message);
            }

            return "不支持的工具：" + name;
        }

        private static Dictionary<string, object> ExtractMessage(
            Dictionary<string, object> root)
        {
            object choicesValue;
            if (!root.TryGetValue("choices", out choicesValue))
            {
                throw new InvalidOperationException("LLM 返回中缺少 choices。");
            }

            List<object> choices = ToObjectList(choicesValue);
            if (choices.Count == 0)
            {
                throw new InvalidOperationException("LLM 没有返回回答。");
            }

            Dictionary<string, object> choice = AsDictionary(choices[0]);
            return AsDictionary(choice["message"]);
        }

        private static string ExtractError(string json)
        {
            try
            {
                JavaScriptSerializer parser = new JavaScriptSerializer();
                Dictionary<string, object> root = AsDictionary(parser.DeserializeObject(json));
                object errorValue;
                if (root.TryGetValue("error", out errorValue))
                {
                    Dictionary<string, object> error = AsDictionary(errorValue);
                    string message = GetString(error, "message");
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        return Limit(message, 220);
                    }
                }
            }
            catch
            {
            }

            return "请检查密钥、模型名称和网络连接。";
        }

        private static string NormalizeForBubble(string value)
        {
            string text = value.Replace("\r", " ").Replace("\n", " ").Trim();
            while (text.Contains("  "))
            {
                text = text.Replace("  ", " ");
            }
            return Limit(text, 260);
        }

        private static string Limit(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value;
            }
            return value.Substring(0, maxLength - 1) + "…";
        }

        internal static Dictionary<string, object> AsDictionary(object value)
        {
            Dictionary<string, object> dictionary = value as Dictionary<string, object>;
            if (dictionary == null)
            {
                throw new InvalidOperationException("接口返回了无法识别的数据格式。");
            }
            return dictionary;
        }

        internal static List<object> ToObjectList(object value)
        {
            List<object> result = new List<object>();
            IEnumerable enumerable = value as IEnumerable;
            if (enumerable == null || value is string)
            {
                return result;
            }
            foreach (object item in enumerable)
            {
                result.Add(item);
            }
            return result;
        }

        internal static string GetString(Dictionary<string, object> values, string name)
        {
            object value;
            return values != null && values.TryGetValue(name, out value) && value != null
                ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : string.Empty;
        }

        internal static double GetDouble(Dictionary<string, object> values, string name,
            double fallback)
        {
            object value;
            if (values != null && values.TryGetValue(name, out value) && value != null)
            {
                double parsed;
                if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }

        internal static HttpClient CreateHttpClient()
        {
            HttpClientHandler handler = new HttpClientHandler();
            IWebProxy proxy = WebRequest.DefaultWebProxy;
            if (proxy != null)
            {
                proxy.Credentials = CredentialCache.DefaultCredentials;
                handler.Proxy = proxy;
                handler.UseProxy = true;
            }
            return new HttpClient(handler, true);
        }
    }

    internal static class WeatherService
    {
        public static async Task<string> GetWeatherAsync(string city)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
            string geocodingUrl = "https://geocoding-api.open-meteo.com/v1/search?name=" +
                Uri.EscapeDataString(city) + "&count=1&language=zh&format=json";

            using (HttpClient client = OpenAiCompatibleAgent.CreateHttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(25);
                string geoText = await client.GetStringAsync(geocodingUrl).ConfigureAwait(false);
                Dictionary<string, object> geo = OpenAiCompatibleAgent.AsDictionary(
                    json.DeserializeObject(geoText));
                object resultsValue;
                if (!geo.TryGetValue("results", out resultsValue))
                {
                    return "没有找到“" + city + "”，请换一个城市名称。";
                }

                List<object> locations = OpenAiCompatibleAgent.ToObjectList(resultsValue);
                if (locations.Count == 0)
                {
                    return "没有找到“" + city + "”，请换一个城市名称。";
                }

                Dictionary<string, object> location = OpenAiCompatibleAgent.AsDictionary(locations[0]);
                double latitude = OpenAiCompatibleAgent.GetDouble(location, "latitude", 0.0);
                double longitude = OpenAiCompatibleAgent.GetDouble(location, "longitude", 0.0);
                string locationName = OpenAiCompatibleAgent.GetString(location, "name");
                string admin1 = OpenAiCompatibleAgent.GetString(location, "admin1");

                string forecastUrl = "https://api.open-meteo.com/v1/forecast?latitude=" +
                    latitude.ToString(CultureInfo.InvariantCulture) + "&longitude=" +
                    longitude.ToString(CultureInfo.InvariantCulture) +
                    "&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m" +
                    "&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
                    "&timezone=auto&forecast_days=1";
                string forecastText = await client.GetStringAsync(forecastUrl)
                    .ConfigureAwait(false);
                Dictionary<string, object> forecast = OpenAiCompatibleAgent.AsDictionary(
                    json.DeserializeObject(forecastText));
                Dictionary<string, object> current = OpenAiCompatibleAgent.AsDictionary(forecast["current"]);
                Dictionary<string, object> daily = OpenAiCompatibleAgent.AsDictionary(forecast["daily"]);

                double temperature = OpenAiCompatibleAgent.GetDouble(current, "temperature_2m", 0.0);
                double feelsLike = OpenAiCompatibleAgent.GetDouble(current, "apparent_temperature", temperature);
                int code = (int)OpenAiCompatibleAgent.GetDouble(current, "weather_code", 0.0);
                double wind = OpenAiCompatibleAgent.GetDouble(current, "wind_speed_10m", 0.0);
                double high = FirstNumber(daily, "temperature_2m_max", temperature);
                double low = FirstNumber(daily, "temperature_2m_min", temperature);
                double rainChance = FirstNumber(daily, "precipitation_probability_max", -1.0);

                string displayLocation = string.IsNullOrWhiteSpace(admin1) ||
                    string.Equals(locationName, admin1, StringComparison.Ordinal)
                    ? locationName
                    : admin1 + " " + locationName;
                string result = string.Format(CultureInfo.InvariantCulture,
                    "{0}现在{1}，{2:0.#}℃，体感{3:0.#}℃；今天{4:0.#}～{5:0.#}℃，风速{6:0.#}km/h",
                    displayLocation, DescribeWeather(code), temperature, feelsLike, low, high, wind);
                if (rainChance >= 0.0)
                {
                    result += string.Format(CultureInfo.InvariantCulture,
                        "，最高降水概率{0:0}%", rainChance);
                }
                return result + "。";
            }
        }

        private static double FirstNumber(Dictionary<string, object> values, string key,
            double fallback)
        {
            object value;
            if (!values.TryGetValue(key, out value))
            {
                return fallback;
            }
            List<object> items = OpenAiCompatibleAgent.ToObjectList(value);
            if (items.Count == 0 || items[0] == null)
            {
                return fallback;
            }
            double parsed;
            return double.TryParse(Convert.ToString(items[0], CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                ? parsed
                : fallback;
        }

        private static string DescribeWeather(int code)
        {
            if (code == 0) return "晴朗";
            if (code <= 3) return "多云";
            if (code == 45 || code == 48) return "有雾";
            if (code >= 51 && code <= 57) return "有毛毛雨";
            if (code >= 61 && code <= 67) return "有雨";
            if (code >= 71 && code <= 77) return "有雪";
            if (code >= 80 && code <= 82) return "有阵雨";
            if (code >= 85 && code <= 86) return "有阵雪";
            if (code >= 95) return "有雷雨";
            return "天气变化中";
        }
    }
}
