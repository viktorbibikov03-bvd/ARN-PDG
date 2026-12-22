using System.Collections.Generic;
using System.Linq;
using VrdoPdg.Model.Entities;
using System;

namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Снимок режима: почасовые напряжения в узлах КП и режимы СКРМ
    /// </summary>
    public sealed class RegimeSnapshot
    {
        /// <summary>
        /// Количество часов в сутках МТ
        /// </summary>
        public const int HourCount = 24;

        /// <summary>
        /// Напряжения по номеру узла и часу
        /// </summary>
        private readonly Dictionary<(int NodeNumber, int Hour), NodeVoltage>
            _voltages =
                [];

        /// <summary>
        /// Режимы СКРМ по коду СКРМ и часу
        /// </summary>
        private readonly Dictionary<(int DeviceId, int Hour), DeviceMode>
            _modes = [];

        /// <summary>
        /// Значения наблюдаемых узлов по номеру узла и часу
        /// </summary>
        private readonly
            Dictionary<(int NodeNumber, int Hour),
                ObservedNodeState> _observedNodes =
                    [];

        /// <summary>
        /// Состояния наблюдаемых реакторов по номеру реактора и часу
        /// </summary>
        private readonly
            Dictionary<(int ReactorNumber, int Hour),
                ObservedReactorState> _observedReactors =
                    [];

        /// <summary>
        /// Напряжения в узлах, упорядоченные по номеру узла и часу
        /// </summary>
        public IReadOnlyList<NodeVoltage> Voltages =>
            [.. _voltages.Values.OrderBy(item => item.NodeNumber).ThenBy(item =>
                item.Hour)];

        /// <summary>
        /// Режимы СКРМ, упорядоченные по коду СКРМ и часу
        /// </summary>
        public IReadOnlyList<DeviceMode> Modes =>
            [.. _modes.Values.OrderBy(item => item.DeviceId).ThenBy(item =>
                item.Hour)];

        /// <summary>
        /// Добавляет или заменяет напряжение в узле
        /// </summary>
        /// <param name="voltage">Напряжение в узле</param>
        public void SetVoltage(NodeVoltage voltage)
        {
            ArgumentNullException.ThrowIfNull(voltage);

            _voltages[(voltage.NodeNumber, voltage.Hour)] = voltage;
        }

        /// <summary>
        /// Добавляет или заменяет режим СКРМ
        /// </summary>
        /// <param name="mode">Режим СКРМ</param>
        public void SetMode(DeviceMode mode)
        {
            ArgumentNullException.ThrowIfNull(mode);

            _modes[(mode.DeviceId, mode.Hour)] = mode;
        }

        /// <summary>
        /// Возвращает напряжение в узле.
        /// </summary>
        /// <param name="nodeNumber">Номер узла</param>
        /// <param name="hour">Час суток</param>
        /// <returns>Напряжение, или <c>null</c>,
        /// если значение отсутствует</returns>
        public double? GetVoltage(int nodeNumber, int hour)
        {
            return _voltages.TryGetValue((nodeNumber, hour), out NodeVoltage? voltage)
                ? voltage.Voltage
                : (double?)null;
        }

        /// <summary>
        /// Возвращает режим СКРМ
        /// </summary>
        /// <param name="deviceId">Код СКРМ</param>
        /// <param name="hour">Час суток</param>
        /// <returns>Режим СКРМ или <c>null</c>,
        /// если значение отсутствует</returns>
        public DeviceMode? GetMode(int deviceId, int hour)
        {

            return _modes.TryGetValue((deviceId, hour), out DeviceMode? mode)
                ? mode
                : null;
        }

        /// <summary>
        /// Сохраняет значения наблюдаемого узла
        /// </summary>
        /// <param name="state">Значения узла</param>
        public void SetObservedNode(ObservedNodeState state)
        {
            ArgumentNullException.ThrowIfNull(state);

            _observedNodes[(state.NodeNumber, state.Hour)] = state;
        }

        /// <summary>
        /// Сохраняет состояние наблюдаемого реактора
        /// </summary>
        /// <param name="state">Состояние реактора</param>
        public void SetObservedReactor(ObservedReactorState state)
        {
            ArgumentNullException.ThrowIfNull(state);

            _observedReactors[(state.ReactorNumber, state.Hour)] = state;
        }

        /// <summary>
        /// Возвращает значения наблюдаемого узла
        /// </summary>
        /// <param name="nodeNumber">Номер узла (ny)</param>
        /// <param name="hour">Час суток</param>
        /// <returns>Значения узла или <c>null</c>,
        /// если узел не найден в МТ</returns>
        public ObservedNodeState? GetObservedNode(int nodeNumber, int hour)
        {
            return _observedNodes.TryGetValue((nodeNumber, hour), out ObservedNodeState? state)
                ? state
                : null;
        }

        /// <summary>
        /// Возвращает состояние наблюдаемого реактора
        /// </summary>
        /// <param name="reactorNumber">Номер реактора (Id)</param>
        /// <param name="hour">Час суток</param>
        /// <returns>Состояние реактора или <c>null</c>,
        /// если реактор не найден в МТ</returns>
        public ObservedReactorState? GetObservedReactor(
            int reactorNumber, int hour)
        {

            return _observedReactors.TryGetValue(
                (reactorNumber, hour), out ObservedReactorState? state)
                    ? state
                    : null;
        }

        /// <summary>
        /// Копирует значения заданного часа из другого снимка
        /// </summary>
        /// <param name="source">Снимок-источник</param>
        /// <param name="hour">Час суток</param>
        public void CopyHour(RegimeSnapshot source, int hour)
        {
            ArgumentNullException.ThrowIfNull(source);

            foreach (NodeVoltage voltage in source._voltages.Values.Where(
                item => item.Hour == hour))
            {
                SetVoltage(voltage);
            }

            foreach (DeviceMode mode in source._modes.Values.Where(item =>
                item.Hour == hour))
            {
                SetMode(mode);
            }

            foreach (ObservedNodeState state in source._observedNodes.Values.
                Where(item => item.Hour == hour))
            {
                SetObservedNode(state);
            }

            foreach (ObservedReactorState state in source._observedReactors.
                Values.Where(item => item.Hour == hour))
            {
                SetObservedReactor(state);
            }
        }
    }
}
