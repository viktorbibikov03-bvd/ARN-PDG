using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.SmpSmzu;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Запуск штатного макроса после ВРДО и чтение сохраненной МТ.
    /// Вызывается в рабочем STA-потоке Rastr.
    /// </summary>
    public sealed class FinalActualizationService
    {
        /// <summary>
        /// Адаптер открытия исходной МТ и чтения расчетных значений.
        /// </summary>
        private readonly IRastrAdapter _adapter;

        /// <summary>
        /// Интерфейс запуска макроса и чтения рассчитанных точек.
        /// </summary>
        private readonly IFinalActualizationAdapter _actualizer;

        /// <summary>
        /// Сервис формирования списка принятых воздействий без записи CSV.
        /// </summary>
        private readonly ResultExportService _export;

        /// <summary>
        /// Записывает рабочий CSV перед запуском штатного макроса.
        /// </summary>
        private readonly ISmpSmzuCsvWriter _writer;

        /// <summary>
        /// Протокол текущего расчета, отображаемый в интерфейсе.
        /// </summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>
        /// Набор наблюдаемых узлов и реакторов итоговых таблиц.
        /// </summary>
        private readonly ObservedObjects _observed;

        /// <summary>
        /// Создает сервис итоговой актуализации
        /// </summary>
        /// <param name="adapter">
        /// Адаптер, поддерживающий IFinalActualizationAdapter.
        /// </param>
        /// <param name="writer">
        /// Модуль записи команд ВРДО в CSV, который читает макрос.
        /// </param>
        /// <param name="protocol">
        /// Протокол.
        /// </param>
        /// <param name="observed">
        /// Объекты итоговых таблиц.
        /// </param>
        public FinalActualizationService(IRastrAdapter adapter,
            ISmpSmzuCsvWriter writer, CalculationProtocol protocol,
            ObservedObjects observed)
        {
            _adapter = adapter ?? throw new ArgumentNullException(
                nameof(adapter));
            _actualizer = adapter as IFinalActualizationAdapter
                ?? throw new ArgumentException(
                "Адаптер не поддерживает итоговую актуализацию МТ",
                nameof(adapter));
            _protocol = protocol ?? throw new ArgumentNullException(
                nameof(protocol));
            _observed = observed ?? throw new ArgumentNullException(
                nameof(observed));
            _writer = writer ?? throw new ArgumentNullException(
                nameof(writer));
            _export = new ResultExportService(writer, protocol);
        }

        /// <summary>
        /// Запускает макрос, читает 24 часа его МТ и проверяет графики.
        /// </summary>
        /// <param name="session">
        /// Исходные данные и CSV, считанные при загрузке.
        /// </param>
        /// <param name="regulated">
        /// Результат принятых воздействий ВРДО до актуализации.
        /// </param>
        /// <param name="progress">
        /// Процент выполнения итогового этапа.
        /// </param>
        /// <param name="cancellationToken">
        /// Токен остановки между обращениями к COM.
        /// </param>
        /// <param name="mandatoryStates">
        /// Снимок обязательных положений с приоритетом CSV.
        /// </param>
        /// <returns>
        /// Актуализированный режим и фактические нарушения.
        /// </returns>
        public FinalActualizationOutcome Complete(SessionData session,
            RegimeSnapshot regulated, Action<int>? progress,
            CancellationToken cancellationToken,
            IReadOnlyList<MandatoryDeviceState>? mandatoryStates = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProtocolEntry group = _protocol.Add(ProtocolTag.Info,
                "Начало итоговой актуализации МТ",
                "Штатный макрос без Excel; исходная МТ ВРДО: "
                + session.MegapointPath);
            try
            {
                var provisional = new CalculationResult(0, DateTime.Now,
                    DateTime.Now, session, regulated,
                    Array.Empty<UnresolvedViolation>(),
                    mandatoryStates: mandatoryStates);
                IReadOnlyList<SmpSmzuRecord> changes =
                    _export.CreateRecords(provisional);
                cancellationToken.ThrowIfCancellationRequested();
                _adapter.Open(session.MegapointPath);
                progress?.Invoke(5);
                string actualizedPath = _actualizer.RunActualizationMacro(
                    session.SmpSmzuPath, session.SmpVzdPath, path =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        _writer.Write(path, session.SmpSmzuDocument,
                            changes);
                    });
                cancellationToken.ThrowIfCancellationRequested();
                _adapter.Open(actualizedPath);
                _protocol.Add(ProtocolTag.Info,
                    "Чтение результата штатного макроса",
                    actualizedPath + "; CSV: " + session.SmpSmzuPath,
                    group);
                progress?.Invoke(50);
                var actual = new RegimeSnapshot();
                var violations = new List<UnresolvedViolation>();
                ProtocolEntry? disabledGroup = null;
                ProtocolEntry? violationGroup = null;
                for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!_actualizer.ReadSavedHour(hour))
                    {
                        throw new VrdoException(
                            "Не удалось прочитать результат актуализации",
                            "ReadPnt: час " + hour
                            + ". Итоговый результат не подтвержден.");
                    }

                    RegimeReader.ReadHour(_adapter, hour,
                        session.ControlPoints, session.Devices,
                        session.FixedDeviceHours, _observed, actual);
                    var required = (mandatoryStates
                        ?? Array.Empty<MandatoryDeviceState>()).Where(state =>
                        state.Hour == hour).ToArray();
                    CheckMandatoryStates(actual, required, hour);
                    CheckVoltages(session, actual, required, hour, group,
                        ref disabledGroup, ref violationGroup, violations);

                    progress?.Invoke(50 + hour * 45 / RegimeSnapshot.HourCount
                        );
                }

                cancellationToken.ThrowIfCancellationRequested();
                _protocol.Add(violations.Count == 0 ? ProtocolTag.Info
                    : ProtocolTag.Warning,
                    "Итоговая актуализация МТ завершена",
                    "Нарушений: " + violations.Count, group);
                progress?.Invoke(100);
                return new FinalActualizationOutcome(actual, violations,
                    actualizedPath, session.SmpSmzuPath);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (VrdoException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new VrdoException("Ошибка итоговой актуализации МТ",
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Проверяет обязательные положения в сохраненной точке МТ.
        /// </summary>
        /// <param name="actual">Считанный режим.</param>
        /// <param name="mandatoryStates">Положения текущего часа.</param>
        /// <param name="hour">Час суток.</param>
        private static void CheckMandatoryStates(RegimeSnapshot actual,
            IReadOnlyList<MandatoryDeviceState> mandatoryStates, int hour)
        {
            foreach (var state in mandatoryStates)
            {
                DeviceMode? mode = actual.GetMode(state.Device.Id,
                    hour);
                if (mode == null || mode.IsOn != state.IsOn)
                {
                    throw new VrdoException((
                        "После актуализации нарушено "
                        + "обязательное положение СКРМ"),
                        state.Device + "; час " + hour
                        + "; требуется " + (state.IsOn ? "Вкл"
                        : "Откл") + (state.FromCsv
                        ? "; источник: smp_smzu.csv"
                        : "; источник: БД"));
                }
            }
        }

        /// <summary>
        /// Проверяет графики и записывает фактические нарушения текущего
        /// часа.
        /// </summary>
        /// <param name="session">Исходные данные.</param>
        /// <param name="actual">Считанный режим.</param>
        /// <param name="mandatoryStates">Положения текущего часа.</param>
        /// <param name="hour">Час суток.</param>
        /// <param name="group">Родительская запись протокола.</param>
        /// <param name="disabledGroup">Группа отключенных объектов.</param>
        /// <param name="violationGroup">Группа нарушений графика.</param>
        /// <param name="violations">Нарушения итогового режима.</param>
        private void CheckVoltages(SessionData session, RegimeSnapshot actual,
            IReadOnlyList<MandatoryDeviceState> mandatoryStates, int hour,
            ProtocolEntry group, ref ProtocolEntry? disabledGroup,
            ref ProtocolEntry? violationGroup,
            List<UnresolvedViolation> violations)
        {
            foreach (ControlPoint cp in session.ControlPoints)
            {
                if (cp.MainNode == null)
                {
                    continue;
                }

                VoltageBounds? bounds =
                    session.Schedule.GetBounds(cp.Id, hour);
                if (bounds == null)
                {
                    continue;
                }

                double? voltage = actual.GetVoltage(
                    cp.MainNode.Number, hour);
                if (!voltage.HasValue)
                {
                    if (mandatoryStates.Any(
                        s => s.Hour == hour
                        && s.Device.Type == DeviceType.Controlled
                        && s.Device.Number == cp.MainNode.Number
                        && !s.IsOn))
                    {
                        _protocol.AddGrouped(ref disabledGroup,
                            ProtocolTag.Info,
                            ("КП отключен заданным положением "
                            + "СКРМ после актуализации"), cp.Name,
                            "узел " + cp.MainNode.Number
                            + "; час " + hour
                            + ("; напряжение не оценивается по "
                            + "графику"), group);
                        continue;
                    }

                    if (session.InitialRegime.GetVoltage(
                        cp.MainNode.Number, hour).HasValue)
                    {
                        throw new VrdoException((
                            "После актуализации отсутствует "
                            + "напряжение КП"),
                            cp.Name + "; узел " + cp.MainNode.Number
                            + "; час " + hour);
                    }

                    continue;
                }

                if (!double.IsFinite(voltage.Value))
                {
                    throw new VrdoException((
                        "Недостоверное напряжение после "
                        + "актуализации"), cp.Name + "; час " + hour);
                }

                if (!bounds.Contains(voltage.Value))
                {
                    violations.Add(new UnresolvedViolation(cp, hour,
                        voltage.Value, bounds));
                    _protocol.AddGrouped(ref violationGroup,
                        ProtocolTag.Warning,
                        ("После актуализации напряжение вне "
                        + "графика"), cp.Name,
                        "узел " + cp.MainNode.Number
                        + "; час " + hour + "; "
                        + RegulationRun.DescribeVoltage(voltage.Value,
                        bounds), group);
                }
            }
        }
    }
}
