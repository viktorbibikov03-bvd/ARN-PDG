using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Schedules;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Получает границы напряжений через Public API и выбирает графики
    /// для конкретных суток ПДГ и расчетных точек мегаточки.
    /// </summary>
    public sealed class PublicApiCkModel : IDatedCkModel,
        IScheduleDiagnosticSource, IVoltageScheduleFallbackSource,
        IDisposable
    {
        /// <summary>
        /// Настройки подключения, сопоставления КП и календаря
        /// </summary>
        private readonly PublicApiSettings _settings;

        /// <summary>
        /// Протокол загрузки и предупреждений о графиках отдельных КП
        /// </summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>
        /// Разбор JSON и выбор действующих ограничений
        /// </summary>
        private readonly PublicApiScheduleReader _reader;

        /// <summary>
        /// HTTP-клиент, создаваемый при первом запросе графиков
        /// </summary>
        private PublicApiClient? _client;

        /// <summary>
        /// Последняя фактическая версия модели в любом режиме запроса
        /// </summary>
        private string? _modelVersion;

        /// <summary>
        /// Создает источник графиков без сетевых обращений при запуске UI
        /// </summary>
        /// <param name="settings">Настройки Public API из
        /// appsettings.json</param>
        /// <param name="protocol">Протокол приложения,
        /// хранящийся в оперативной памяти</param>
        /// <param name="client">Подменяемый транспорт для тестов;
        /// null создает штатный клиент</param>
        public PublicApiCkModel(PublicApiSettings settings,
            CalculationProtocol protocol, PublicApiClient? client = null)
        {
            _settings = settings;
            _protocol = protocol;
            _client = client;
            _reader = new PublicApiScheduleReader(settings, protocol);
        }

        /// <inheritdoc />
        public string SourceName => "ОИК «СК-11»: Public API; модель " +
            _settings.ModelUid + "; версия " +
            (_modelVersion ?? _settings.ModelVersion);

        /// <inheritdoc />
        public bool DiagnosticsOnly => _settings.DiagnosticsOnly;

        /// <inheritdoc />
        public DateTime GetScheduleDate()
        {
            if (!string.IsNullOrWhiteSpace(_settings.ScheduleDate))
            {
                return DateTime.ParseExact(_settings.ScheduleDate,
                    "yyyy-MM-dd", CultureInfo.InvariantCulture).Date;
            }

            using var reader = new StreamReader(_settings.ScheduleDateFile);
            string value = reader.ReadLine() ?? string.Empty;

            if (!DateTime.TryParseExact(value.Trim(),
                _settings.ScheduleDateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date))
            {
                throw new InvalidDataException(
                    "Дата ПДГ не соответствует формату " +
                    _settings.ScheduleDateFormat + ": " +
                    _settings.ScheduleDateFile);
            }
            return date.Date;
        }

        /// <inheritdoc />
        public IReadOnlyList<VoltageBounds> GetVoltageSchedule(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date)
        {
            if (DiagnosticsOnly)
            {
                CollectDiagnostics();
                return Array.Empty<VoltageBounds>();
            }

            _protocol.Add(ProtocolTag.Info, "Дата графиков Public API",
                date.ToString("dd.MM.yyyy") + "; время точки 1: " +
                _settings.FirstHourTime + "; сдвиг к API, ч: " +
                _settings.GraphTimeOffsetHours);

            _client ??= new PublicApiClient(_settings);

            string response = _client.GetVoltageLimitsAsync().
                GetAwaiter().GetResult();

            IReadOnlyList<VoltageBounds> bounds = _reader.Read(response,
                controlPoints, date, allowMissing: true);
            _modelVersion = _reader.ModelVersion;

            return bounds;
        }

        /// <inheritdoc />
        public void CollectDiagnostics()
        {
            var log = new PublicApiResponseLog(_settings);
            string response;
            try
            {
                _client ??= new PublicApiClient(_settings);
                response = _client.GetVoltageLimitsAsync()
                    .GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                try
                {
                    log.WriteFailure(exception);
                }
                catch (Exception logError)
                {
                    throw new VrdoException(
                        "Ошибка запроса и записи лога Public API",
                        exception.Message + Environment.NewLine +
                        log.FullPath + "; " + logError.Message, exception);
                }

                throw new VrdoException("Не получен ответ Public API",
                    exception.Message + Environment.NewLine +
                        "Лог: " + log.FullPath, exception);
            }

            (int Points, int Limits, string Version, bool HasData) summary;

            try
            {
                summary = log.WriteResponse(response);
            }
            catch (Exception exception)
            {
                throw new VrdoException(
                    "Не удалось сохранить ответ Public API в лог",
                    log.FullPath + Environment.NewLine +
                        exception.Message, exception);
            }

            _modelVersion = summary.Version;
            _protocol.Add(ProtocolTag.Info, "Ответ Public API сохранен в лог",
                log.FullPath + "; версия модели: " + summary.Version +
                "; КП: " + summary.Points + "; наборов ограничений: " +
                summary.Limits);

            if (!summary.HasData || summary.Points == 0 || summary.Limits == 0)
            {
                _protocol.Add(ProtocolTag.Warning,
                    "Проверьте содержимое ответа Public API",
                    "Ответ сохранен полностью, но раздел графиков пуст " +
                    "или имеет неожиданный формат. Лог: " + log.FullPath);
            }
        }

        /// <summary>
        /// Освобождает HTTP-соединения при закрытии приложения.
        /// </summary>
        public void Dispose()
        {
            _client?.Dispose();
        }
    }
}
