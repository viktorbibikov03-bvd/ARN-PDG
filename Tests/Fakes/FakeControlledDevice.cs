using System;
using System.Collections.Generic;

namespace VrdoPdg.Tests.Fakes
{
    /// <summary>
    /// Управляемое СКРМ тестовой модели режима: загрузка равна исходной,
    /// ограниченной пределами реактивной мощности, а вклад в напряжение
    /// пропорционален изменению загрузки
    /// </summary>
    /// <remarks>
    /// Создает управляемое СКРМ
    /// </remarks>
    /// <param name="reactivePower">Исходная загрузка, Мвар</param>
    /// <param name="minReactivePower">Qmin, Мвар</param>
    /// <param name="maxReactivePower">Qmax, Мвар</param>
    /// <param name="voltagePerMvar">Изменение напряжения на 1 Мвар, кВ</param>
    /// <param name="nodes">Узлы, напряжение в которых зависит от СКРМ</param>
    internal sealed class FakeControlledDevice(
        double reactivePower,
        double minReactivePower,
        double maxReactivePower,
        double voltagePerMvar,
        params int[] nodes)
    {
        /// <summary>
        /// Узлы, напряжение в которых зависит от СКРМ
        /// </summary>
        private readonly HashSet<int> _nodes = [.. nodes];

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; set; } = true;

        /// <summary>
        /// Исходная загрузка, Мвар
        /// </summary>
        public double InitialReactivePower { get; } = reactivePower;

        /// <summary>
        /// Qmin, Мвар
        /// </summary>
        public double MinReactivePower { get; set; } = minReactivePower;

        /// <summary>
        /// Qmax, Мвар
        /// </summary>
        public double MaxReactivePower { get; set; } = maxReactivePower;

        /// <summary>
        /// Заданное напряжение, кВ
        /// </summary>
        public double SetVoltage { get; set; } = 230;

        /// <summary>
        /// Локальное напряжение поддерживается по уставке в тестах режима U
        /// </summary>
        public bool UsesVoltageControl { get; set; }

        /// <summary>
        /// Изменение напряжения на 1 Мвар, кВ
        /// </summary>
        public double VoltagePerMvar { get; } = voltagePerMvar;

        /// <summary>
        /// Текущая загрузка, Мвар
        /// </summary>
        public double ReactivePower => Math.Min(Math.Max(
            InitialReactivePower, MinReactivePower), MaxReactivePower);

        /// <summary>
        /// Возвращает вклад СКРМ в напряжение узла
        /// </summary>
        /// <param name="nodeNumber">Номер узла</param>
        /// <returns>Изменение напряжения, кВ</returns>
        public double GetEffect(int nodeNumber)
        {
            return IsOn && _nodes.Contains(nodeNumber)
                ? VoltagePerMvar * (ReactivePower - InitialReactivePower)
                : 0;
        }
    }
}
