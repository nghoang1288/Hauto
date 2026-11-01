using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Hauto.Core;
using Hauto.Model;
using Newtonsoft.Json;

namespace Hauto.Services
{
    public class NotificationService
    {
        private static readonly Lazy<NotificationService> _instance = new(() => new NotificationService());
        public static NotificationService Instance => _instance.Value;

        private readonly HttpClient _httpClient;

        private NotificationService()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
        }

        public async Task<bool> NotifyAsync(string message, string? title = null, SettingData? settings = null)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;

            settings ??= SettingsService.LoadSavedData();
            if (settings == null) return false;

            string fullMessage = string.IsNullOrWhiteSpace(title)
                ? $"🤖 [Hautoo] {message}"
                : $"🤖 [Hautoo] [{title}]\n{message}";

            bool anySuccess = false;

            // 1. Telegram Bot
            if (!string.IsNullOrWhiteSpace(settings.TelegramBotToken) && !string.IsNullOrWhiteSpace(settings.TelegramChatId))
            {
                try
                {
                    bool tgOk = await SendTelegramAsync(settings.TelegramBotToken, settings.TelegramChatId, fullMessage);
                    if (tgOk) anySuccess = true;
                }
                catch (Exception ex)
                {
                    AppLogger.LogWarn($"Telegram notification failed: {ex.Message}");
                }
            }

            // 2. Discord Webhook
            if (!string.IsNullOrWhiteSpace(settings.DiscordWebhookUrl))
            {
                try
                {
                    bool dcOk = await SendDiscordWebhookAsync(settings.DiscordWebhookUrl, fullMessage);
                    if (dcOk) anySuccess = true;
                }
                catch (Exception ex)
                {
                    AppLogger.LogWarn($"Discord notification failed: {ex.Message}");
                }
            }

            return anySuccess;
        }

        public async Task<bool> SendTelegramAsync(string token, string chatId, string text)
        {
            try
            {
                string url = $"https://api.telegram.org/bot{token.Trim()}/sendMessage";
                var payload = new
                {
                    chat_id = chatId.Trim(),
                    text = System.Net.WebUtility.HtmlEncode(text ?? string.Empty),
                    parse_mode = "HTML"
                };

                string json = JsonConvert.SerializeObject(payload);
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using var response = await _httpClient.PostAsync(url, content);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"SendTelegramAsync error: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> SendDiscordWebhookAsync(string webhookUrl, string contentText)
        {
            try
            {
                var payload = new
                {
                    content = contentText,
                    username = "Hautoo Automation"
                };

                string json = JsonConvert.SerializeObject(payload);
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using var response = await _httpClient.PostAsync(webhookUrl.Trim(), content);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"SendDiscordWebhookAsync error: {ex.Message}");
                return false;
            }
        }
    }
}
