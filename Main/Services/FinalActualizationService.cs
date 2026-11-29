using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.SmpSmzu;

namespace VrdoPdg.Model.Services
{
    /// <summary>Однократная актуализация после ВРДО. Вызывается в рабочем STA-потоке Rastr.</summary>
    public sealed class FinalActualizationService
    {
        private readonly IRastrAdapter _adapter;
        private readonly IFinalActualizationAdapter _actualizer;
        private readonly ISmpSmzuCsvWriter _writer;
        private readonly ResultExportService _export;
        private readonly CalculationProtocol _protocol;
        private readonly ObservedObjects _observed;

        /// <summary>Создает сервис итоговой актуализации.</summary>
        /// <param name="adapter">Адаптер, поддерживающий IFinalActualizationAdapter.</param>
        /// <param name="writer">Модуль записи CSV.</param>
        /// <param name="protocol">Протокол.</param>
        /// <param name="observed">Объекты итоговых таблиц.</param>
        public FinalActualizationService(IRastrAdapter adapter, ISmpSmzuCsvWriter writer,
            CalculationProtocol protocol, ObservedObjects observed)
        {
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            _actualizer = adapter as IFinalActualizationAdapter
                ?? throw new ArgumentException("Адаптер не поддерживает итоговую актуализацию МТ", nameof(adapter));
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _protocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
            _observed = observed ?? throw new ArgumentNullException(nameof(observed));
            _export = new ResultExportService(writer, protocol);
        }

        /// <summary>Актуализирует все 24 часа, сохраняет результат и заново проверяет границы графика.</summary>
        /// <param name="session">Исходные данные и CSV, считанные при загрузке.</param>
        /// <param name="regulated">Результат принятых воздействий ВРДО до актуализации.</param>
        /// <param name="progress">Процент выполнения итогового этапа.</param>
        /// <param name="cancellationToken">Токен остановки между обращениями к COM.</param>
        /// <returns>Актуализированный режим и фактические нарушения.</returns>
        /// <param name="mandatoryStates">Снимок обязательных положений с приоритетом CSV.</param>
        public FinalActualizationOutcome Complete(SessionData session, RegimeSnapshot regulated,
            Action<int>? progress, CancellationToken cancellationToken,
            IReadOnlyList<MandatoryDeviceState>? mandatoryStates = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(session.MegapointPath))!,
                "VRDO_Actualized", DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N"));
            ProtocolEntry group = _protocol.Add(ProtocolTag.Info, "Начало итоговой актуализации МТ",
                "Actualize(1, 24, 0, 0); исходная МТ: " + session.MegapointPath);
            try
            {
                var provisional = new CalculationResult(0, DateTime.Now, DateTime.Now, session, regulated,
                    Array.Empty<UnresolvedViolation>(), mandatoryStates: mandatoryStates);
                IReadOnlyList<SmpSmzuRecord> changes = _export.CreateRecords(provisional);
                Directory.CreateDirectory(directory);
                string csvPath = Path.Combine(directory, "smp_smzu.csv");
                string megapointPath = Path.Combine(directory, "smzu_mega_act.mptsmz");
                _writer.Write(csvPath, session.SmpSmzuDocument, changes);
                cancellationToken.ThrowIfCancellationRequested();
                // Все изменения в рабочих таблицах после ProcessHour отменены.
                // Воспроизводим полный почасовой набор команд на исходной МТ, а не только последний час.
                _adapter.Open(session.MegapointPath);
                progress?.Invoke(5);
                _actualizer.Actualize(session.SmpSmzuDocument, session.SmpVzdDocument, changes);
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke(50);
                var actual = new RegimeSnapshot();
                var violations = new List<UnresolvedViolation>();
                for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!_actualizer.ReadSavedHour(hour))
                        throw new VrdoException("Не удалось прочитать результат актуализации",
                            "ReadPnt: час " + hour + ". Итоговый результат не подтвержден.");
                    RegimeReader.ReadHour(_adapter, hour, session.ControlPoints, session.Devices,
                        session.FixedDeviceHours, _observed, actual);
                    foreach (var state in mandatoryStates ?? Array.Empty<MandatoryDeviceState>())
                    {
                        if (state.Hour != hour) continue;
                        DeviceMode? mode = actual.GetMode(state.Device.Id, hour);
                        if (mode == null || mode.IsOn != state.IsOn)
                            throw new VrdoException("После актуализации нарушено обязательное положение СКРМ",
                                state.Device + "; час " + hour + "; требуется " + (state.IsOn ? "Вкл" : "Откл")
                                + (state.FromCsv ? "; источник: smp_smzu.csv" : "; источник: БД"));
                    }
                    foreach (ControlPoint cp in session.ControlPoints)
                    {
                        if (cp.MainNode == null) continue;
                        VoltageBounds? bounds = session.Schedule.GetBounds(cp.Id, hour);
                        if (bounds == null) continue;
                        double? voltage = actual.GetVoltage(cp.MainNode.Number, hour);
                        if (!voltage.HasValue)
                        {
                            if ((mandatoryStates ?? Array.Empty<MandatoryDeviceState>()).Any(s => s.Hour == hour
                                && s.Device.Type == DeviceType.Controlled && s.Device.Number == cp.MainNode.Number && !s.IsOn))
                            {
                                _protocol.Add(ProtocolTag.Info, "КП отключен заданным положением СКРМ после актуализации",
                                    cp.Name + "; узел " + cp.MainNode.Number + "; час " + hour + "; напряжение не оценивается по графику", group);
                                continue;
                            }
                            if (session.InitialRegime.GetVoltage(cp.MainNode.Number, hour).HasValue)
                                throw new VrdoException("После актуализации отсутствует напряжение КП",
                                    cp.Name + "; узел " + cp.MainNode.Number + "; час " + hour);
                            continue;
                        }
                        if (!double.IsFinite(voltage.Value))
                            throw new VrdoException("Недостоверное напряжение после актуализации",
                                cp.Name + "; час " + hour);
                        if (!bounds.Contains(voltage.Value))
                        {
                            violations.Add(new UnresolvedViolation(cp, hour, voltage.Value, bounds));
                            _protocol.Add(ProtocolTag.Warning, "После актуализации напряжение вне графика",
                                cp.Name + "; узел " + cp.MainNode.Number + "; час " + hour + "; "
                                    + RegulationRun.DescribeVoltage(voltage.Value, bounds), group);
                        }
                    }
                    progress?.Invoke(50 + hour * 45 / RegimeSnapshot.HourCount);
                }
                cancellationToken.ThrowIfCancellationRequested();
                string? savedMegapointPath = megapointPath;
                try { _actualizer.SaveActualizedMegapoint(megapointPath); }
                catch (Exception exception) when (
                    exception.Message.Contains("отсутствует лицензия", StringComparison.OrdinalIgnoreCase)
                    || exception.Message.Contains("license is missing", StringComparison.OrdinalIgnoreCase)
                    || exception.Message.Contains("not licensed", StringComparison.OrdinalIgnoreCase))
                {
                    // Успешно рассчитанные и прочитанные точки можно показать в ПО.
                    // Недоступную по лицензии функцию сохранения не подменяем.
                    savedMegapointPath = null;
                    _protocol.Add(ProtocolTag.Warning, "МТ не сохранена: ограничение лицензии Rastr",
                        exception.Message + "; результат актуализации показан в таблице; CSV: " + csvPath, group);
                }
                cancellationToken.ThrowIfCancellationRequested();
                _protocol.Add(violations.Count == 0 ? ProtocolTag.Info : ProtocolTag.Warning,
                    "Итоговая актуализация МТ завершена",
                    "нарушений: " + violations.Count + "; МТ: " + (savedMegapointPath ?? "не сохранена — ограничение лицензии")
                        + "; CSV: " + csvPath, group);
                progress?.Invoke(100);
                return new FinalActualizationOutcome(actual, violations, savedMegapointPath, csvPath);
            }
            catch (OperationCanceledException) { throw; }
            catch (VrdoException) { throw; }
            catch (Exception exception)
            {
                throw new VrdoException("Ошибка итоговой актуализации МТ",
                    exception.Message + "; каталог результата: " + directory, exception);
            }
        }
    }
}
