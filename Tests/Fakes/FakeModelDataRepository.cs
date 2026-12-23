using System;
using System.Collections.Generic;
using System.Linq;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.Tests.Fakes
{
    /// <summary>
    /// Репозиторий БД в оперативной памяти для модульных тестов
    /// </summary>
    internal sealed class FakeModelDataRepository : IModelDataRepository
    {
        /// <summary>
        /// Энергосистемы
        /// </summary>
        public List<PowerSystem> PowerSystems { get; } =
            [];

        /// <summary>
        /// КП
        /// </summary>
        public List<ControlPoint> ControlPoints { get; } =
            [];

        /// <summary>
        /// СКРМ
        /// </summary>
        public List<Device> Devices { get; } = [];

        /// <summary>
        /// Строки таблиц эффективности
        /// </summary>
        public List<EfficiencyEntry> EfficiencyEntries { get; } =
            [];

        /// <summary>
        /// Границы графиков напряжений
        /// </summary>
        public List<VoltageBounds> Schedule { get; } =
            [];

        /// <summary>
        /// Сохраненные напряжения в узлах
        /// </summary>
        public List<NodeVoltage> SavedVoltages { get; } =
            [];

        /// <summary>
        /// Сохраненные режимы СКРМ
        /// </summary>
        public List<DeviceMode> SavedModes { get; } =
            [];

        /// <summary>
        /// Имена методов, которые завершаются ошибкой обращения к БД
        /// </summary>
        public HashSet<string> FailingMethods { get; } =
            [];

        /// <summary>
        /// Обязательные состояния устройств тестовой модели
        /// </summary>
        public Dictionary<int, MandatoryPosition> MandatoryPositions
            { get; } = [];

        /// <inheritdoc/>
        public IReadOnlyDictionary<int, MandatoryPosition>
            GetMandatoryPositions()
        {
            CheckFailure(nameof(GetMandatoryPositions));
            return new Dictionary<int, MandatoryPosition>(MandatoryPositions);
        }

        /// <inheritdoc/>
        public void SaveMandatoryPositions(
            IReadOnlyDictionary<int, MandatoryPosition> positions)
        {
            CheckFailure(nameof(SaveMandatoryPositions));
            MandatoryPositions.Clear();

            foreach (var pair in positions.Where(item =>
                item.Value != MandatoryPosition.Unspecified))
            {
                MandatoryPositions.Add(pair.Key, pair.Value);
            }
        }

        /// <inheritdoc/>
        public ControlPoint SaveMainNode(int controlPointId, int nodeNumber,
            Action<ControlPoint, ControlPoint> saveLayout)
        {
            CheckFailure(nameof(SaveMainNode));
            ControlPoint before = ControlPoints.Single(point =>
                point.Id == controlPointId);
            var nodes = before.Nodes.Where(node => !node.IsMain
                && node.Number != nodeNumber).ToList();
            nodes.Add(new ControlPointNode(nodeNumber, true));
            var after = new ControlPoint(before.Id, before.PowerSystemId,
                before.Name, nodes, before.NominalVoltage);
            saveLayout(before, after);
            ControlPoints[ControlPoints.IndexOf(before)] = after;

            return after;
        }

        /// <inheritdoc/>
        public IReadOnlyList<PowerSystem> GetPowerSystems()
        {
            return [.. PowerSystems];
        }

        /// <inheritdoc/>
        public IReadOnlyList<ControlPoint> GetControlPoints()
        {
            CheckFailure(nameof(GetControlPoints));
            return [.. ControlPoints];
        }

        /// <inheritdoc/>
        public IReadOnlyList<Device> GetDevices()
        {
            return [.. Devices];
        }

        /// <inheritdoc/>
        public IReadOnlyList<EfficiencyEntry> GetEfficiencyEntries()
        {
            CheckFailure(nameof(GetEfficiencyEntries));
            return [.. EfficiencyEntries];
        }

        /// <inheritdoc/>
        public Device AddDevice(DeviceType type, string name, int number,
            SwitchedDeviceKind? switchedKind)
        {
            int id = Devices.Count == 0
                ? 1
                : Devices.Max(device => device.Id) + 1;
            Device device = new(id, type, name, number, switchedKind);
            Devices.Add(device);

            return device;
        }

        /// <inheritdoc/>
        public void SaveEfficiencyTable(int controlPointId,
            IReadOnlyList<(int DeviceId, int Priority)> priorities)
        {
            List<EfficiencyEntry> others = [.. EfficiencyEntries.Where(
                entry => entry.ControlPointId != controlPointId)];

            Dictionary<int, int?> defaults = EfficiencyEntries
                .Where(entry => entry.ControlPointId == controlPointId)
                    .ToDictionary(entry => entry.DeviceId, entry =>
                        entry.DefaultPriority);

            EfficiencyEntries.Clear();
            EfficiencyEntries.AddRange(others);

            foreach (var (DeviceId, Priority) in priorities)
            {
                defaults.TryGetValue(DeviceId, out int? defaultPriority);
                EfficiencyEntries.Add(
                    new EfficiencyEntry(controlPointId, DeviceId,
                        Priority, defaultPriority));
            }

            foreach (KeyValuePair<int, int?> pair in defaults.Where(
                pair => pair.Value.HasValue && priorities.All(
                    priority => priority.DeviceId != pair.Key)))
            {
                EfficiencyEntries.Add(new EfficiencyEntry(
                    controlPointId, pair.Key, null, pair.Value));
            }
        }

        /// <inheritdoc/>
        public IReadOnlyList<VoltageBounds> GetVoltageSchedule()
        {
            CheckFailure(nameof(GetVoltageSchedule));
            return [.. Schedule];
        }

        /// <inheritdoc/>
        public void SaveVoltageSchedule(IReadOnlyList<VoltageBounds> bounds)
        {
            CheckFailure(nameof(SaveVoltageSchedule));
            Schedule.Clear();
            Schedule.AddRange(bounds);
        }

        /// <inheritdoc/>
        public void SaveRegime(IReadOnlyList<NodeVoltage> voltages,
            IReadOnlyList<DeviceMode> modes)
        {
            CheckFailure(nameof(SaveRegime));
            SavedVoltages.Clear();
            SavedVoltages.AddRange(voltages);
            SavedModes.Clear();
            SavedModes.AddRange(modes);
        }

        /// <summary>
        /// Завершает метод ошибкой обращения к БД, если метод задан в
        /// перечне <see cref="FailingMethods"/>
        /// </summary>
        /// <param name="method">Имя метода</param>
        private void CheckFailure(string method)
        {
            if (FailingMethods.Contains(method))
            {
                throw new InvalidOperationException("database is locked");
            }
        }
    }
}
