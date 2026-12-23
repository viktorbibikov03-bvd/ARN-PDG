using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Windows Negotiate, кэш Bearer-токена и выполнение Lua в Public API.
    /// Токены и учетные данные не записываются в протокол или файлы.
    /// </summary>
    public sealed class PublicApiClient : IDisposable
    {
        /// <summary>
        /// Настройки адресов и модели SCADA.
        /// </summary>
        private readonly PublicApiSettings _settings;

        /// <summary>
        /// Клиент Windows-аутентификации для запроса токена.
        /// </summary>
        private readonly HttpClient _authentication;

        /// <summary>
        /// Клиент API, использующий только Bearer-токен.
        /// </summary>
        private readonly HttpClient _api;

        /// <summary>
        /// Защита обновления токена от параллельных запросов.
        /// </summary>
        private readonly SemaphoreSlim _tokenLock = new(1);

        /// <summary>
        /// Последний полученный токен доступа.
        /// </summary>
        private string? _token;

        /// <summary>
        /// Время безопасного истечения токена с запасом на запрос.
        /// </summary>
        private DateTimeOffset _expiresAt;

        /// <summary>
        /// Создает клиент с учетными данными текущего пользователя Windows.
        /// Проверка сертификатов HTTPS остается штатной.
        /// </summary>
        /// <param name="settings">Настройки Public API из
        /// appsettings.json</param>
        public PublicApiClient(PublicApiSettings settings)
            : this(settings, useDefaultCredentials =>
                CreateHttpClient(useDefaultCredentials))
        {
        }

        /// <summary>
        /// Создает клиент с фабрикой принадлежащих ему транспортов.
        /// При отказе освобождает уже созданные клиенты
        /// </summary>
        /// <param name="settings">Настройки Public API</param>
        /// <param name="createClient">Фабрика транспорта: true для
        /// Windows-аутентификации, false для Bearer-запросов</param>
        internal PublicApiClient(PublicApiSettings settings,
            Func<bool, HttpClient> createClient)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(createClient);
            settings.ValidateConnection();
            HttpClient authentication = createClient(true);
            HttpClient? api = null;

            try
            {
                api = createClient(false);
                authentication.Timeout = TimeSpan.FromSeconds(
                    settings.TimeoutSeconds);
                api.Timeout = authentication.Timeout;
                _settings = settings;
                _authentication = authentication;
                _api = api;
            }
            catch
            {
                api?.Dispose();
                authentication.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Создает клиент с подменяемым транспортом для проверки HTTP.
        /// Переданные клиенты освобождаются вместе с этим объектом.
        /// </summary>
        /// <param name="settings">Настройки серверов и версии SCADA</param>
        /// <param name="authentication">Транспорт получения токена
        /// через Windows Negotiate</param>
        /// <param name="api">Транспорт запросов Lua с Bearer-токеном</param>
        public PublicApiClient(PublicApiSettings settings,
            HttpClient authentication, HttpClient api)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(authentication);
            ArgumentNullException.ThrowIfNull(api);

            settings.ValidateConnection();
            _settings = settings;
            _authentication = authentication;
            _api = api;
            _authentication.Timeout = TimeSpan.FromSeconds(
                settings.TimeoutSeconds);
            _api.Timeout = _authentication.Timeout;
        }

        /// <summary>
        /// Создает HTTP-транспорт с проверкой отзыва сертификатов
        /// </summary>
        /// <param name="useDefaultCredentials">Использовать учетную запись
        /// Windows для получения токена</param>
        /// <param name="handler">Обработчик HTTP; null создает штатный.
        /// После передачи обработчиком владеет создаваемый клиент</param>
        /// <returns>Клиент, владеющий своим обработчиком HTTP</returns>
        [SuppressMessage("Reliability", "CA2000",
            Justification = "Обработчиком владеет HttpClient; при отказе " +
                "создания он освобождается в catch.")]
        internal static HttpClient CreateHttpClient(bool useDefaultCredentials,
            HttpClientHandler? handler = null)
        {
            handler ??= new();

            try
            {
                handler.UseDefaultCredentials = useDefaultCredentials;
                handler.AllowAutoRedirect = false;
                handler.CheckCertificateRevocationList = true;
                return new HttpClient(handler, disposeHandler: true);
            }
            catch
            {
                handler.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Получает графики Lua-скриптом из ресурсов сборки.
        /// При HTTP 401 один раз обновляет токен и повторяет запрос.
        /// </summary>
        /// <returns>JSON с версией модели и массивом VoltageControlPoint</returns>
        public async Task<string> GetVoltageLimitsAsync()
        {
            using Stream script = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(
                    "VrdoPdg.Infrastructure.VoltageLimits.lua")
                ?? throw new InvalidOperationException(
                    "Не найден встроенный Lua-скрипт графиков напряжения.");

            using var reader = new StreamReader(script, Encoding.UTF8);
            string lua = await reader.ReadToEndAsync().ConfigureAwait(false);
            string body = JsonSerializer.Serialize(new
            {
                luaScript = lua,
                collectStdout = true
            });
            string address = _settings.ModelsUrl.TrimEnd('/') + "/" +
                Uri.EscapeDataString(_settings.ModelUid) + "/versions/" +
                Uri.EscapeDataString(_settings.ModelVersion) +
                "/execute-script";

            bool refresh = false;

            while (true)
            {
                string token = await GetTokenAsync(refresh)
                    .ConfigureAwait(false);

                using var request =
                    new HttpRequestMessage(HttpMethod.Post, address);
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(body, Encoding.UTF8,
                    "application/json");

                using HttpResponseMessage response =
                    await _api.SendAsync(request).ConfigureAwait(false);

                if (response.StatusCode ==
                    HttpStatusCode.Unauthorized && !refresh)
                {
                    refresh = true;
                    continue;
                }

                RequireSuccess(response, "Выполнение Lua в Public API");

                return await response.Content.
                    ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Получает токен, учитывая expires_in и принудительное обновление.
        /// </summary>
        /// <param name="refresh">Обновить токен после отказа HTTP 401</param>
        /// <returns>Непустой токен доступа без записи в протокол</returns>
        private async Task<string> GetTokenAsync(bool refresh)
        {
            await _tokenLock.WaitAsync().ConfigureAwait(false);

            try
            {
                if (!refresh && _token != null &&
                    DateTimeOffset.UtcNow < _expiresAt)
                {
                    return _token;
                }

                using HttpResponseMessage response =
                    await _authentication.PostAsync(
                        new Uri(_settings.TokenUrl, UriKind.RelativeOrAbsolute), null).
                        ConfigureAwait(false);

                RequireSuccess(response, "Windows-аутентификация API");
                string content = await response.Content.ReadAsStringAsync().
                    ConfigureAwait(false);
                using JsonDocument document = JsonDocument.Parse(content);
                JsonElement root = document.RootElement;

                if (!root.TryGetProperty("access_token", out var value)
                    || value.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(value.GetString()))
                {
                    throw new InvalidOperationException(
                        "Сервер авторизации не вернул access_token.");
                }

                _token = value.GetString()!;
                double seconds = 240;

                if (root.TryGetProperty("expires_in", out var expires)
                    && double.TryParse(expires.ToString(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double lifetime)
                    && double.IsFinite(lifetime))
                {
                    seconds = Math.Clamp(lifetime - 30, 0, 86400);
                }

                _expiresAt = DateTimeOffset.UtcNow.AddSeconds(seconds);
                return _token;
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        /// <summary>
        /// Проверяет HTTP-статус без вывода токенов или тела авторизации.
        /// </summary>
        /// <param name="response">Ответ сервера авторизации
        /// или Public API</param>
        /// <param name="operation">Название операции для
        /// протокола интерфейса</param>
        private static void RequireSuccess(HttpResponseMessage response,
            string operation)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(operation + ": HTTP " +
                    (int)response.StatusCode + " " + response.StatusCode,
                    null, response.StatusCode);
            }
        }

        /// <summary>
        /// Освобождает HTTP-транспорты и блокировку обновления токена.
        /// </summary>
        public void Dispose()
        {
            _authentication.Dispose();
            _api.Dispose();
            _tokenLock.Dispose();
        }
    }
}
