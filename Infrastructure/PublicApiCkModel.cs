using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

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
        IVoltageScheduleFallbackSource, IDisposable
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
        /// Последняя фактическая версия модели в ответе Public API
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
            _protocol.Add(ProtocolTag.Info, "Дата графиков Public API",
                date.ToString("dd.MM.yyyy") + "; время точки 1: " +
                _settings.FirstHourTime);

            _client ??= new PublicApiClient(_settings);

            string response = _client.GetVoltageLimitsAsync().
                GetAwaiter().GetResult();

            IReadOnlyList<VoltageBounds> bounds = _reader.Read(response,
                controlPoints, date, allowMissing: true);
            _modelVersion = _reader.ModelVersion;

            return bounds;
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
