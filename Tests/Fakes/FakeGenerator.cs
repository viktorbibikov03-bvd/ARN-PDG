using System;
using System.Collections.Generic;

namespace VrdoPdg.Tests.Fakes
{
    /// <summary>
    /// Генератор тестовой модели режима: загрузка по реактивной мощности
    /// линейно зависит от заданного напряжения и ограничена пределами;
    /// вклад в напряжение пропорционален изменению загрузки
    /// </summary>
    /// <remarks>
    /// Создает генератор
    /// </remarks>
    /// <param name="nodeNumber">Узел подключения</param>
    /// <param name="setVoltage">Исходное заданное напряжение, кВ</param>
    /// <param name="reactivePower">Исходная загрузка, Мвар</param>
    /// <param name="minReactivePower">Qmin, Мвар</param>
    /// <param name="maxReactivePower">Qmax, Мвар</param>
    /// <param name="reactivePowerPerKv">Изменение загрузки на 1 кВ
    /// заданного напряжения, Мвар</param>
    /// <param name="voltagePerMvar">Изменение напряжения на 1 Мвар, кВ</param>
    /// <param name="nodes">Узлы, напряжение в которых зависит
    /// от генератора</param>
    internal sealed class FakeGenerator(
        int nodeNumber,
        double setVoltage,
        double reactivePower,
        double minReactivePower,
        double maxReactivePower,
        double reactivePowerPerKv,
        double voltagePerMvar,
        params int[] nodes)
    {
        /// <summary>
        /// Узлы, напряжение в которых зависит от генератора
        /// </summary>
        private readonly HashSet<int> _nodes = [.. nodes];

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; set; } = true;

        /// <summary>
        /// Узел подключения
        /// </summary>
        public int NodeNumber { get; } = nodeNumber;

        /// <summary>
        /// Активная мощность, МВт
        /// </summary>
        public double ActivePower { get; set; } = 100;

        /// <summary>
        /// Заданное напряжение, кВ
        /// </summary>
        public double SetVoltage { get; set; } = setVoltage;

        /// <summary>
        /// Исходное заданное напряжение, кВ
        /// </summary>
        public double InitialSetVoltage { get; } = setVoltage;

        /// <summary>
        /// Исходная загрузка, Мвар
        /// </summary>
        public double InitialReactivePower { get; } = reactivePower;

        /// <summary>
        /// Qmin, Мвар
        /// </summary>
        public double MinReactivePower { get; } = minReactivePower;

        /// <summary>
        /// Qmax, Мвар
        /// </summary>
        public double MaxReactivePower { get; } = maxReactivePower;

        /// <summary>
        /// Изменение загрузки на 1 кВ заданного напряжения, Мвар
        /// </summary>
        public double ReactivePowerPerKv { get; } = reactivePowerPerKv;

        /// <summary>
        /// Изменение напряжения на 1 Мвар, кВ
        /// </summary>
        public double VoltagePerMvar { get; } = voltagePerMvar;

        /// <summary>
        /// Текущая загрузка, Мвар
        /// </summary>
        public double ReactivePower
        {
            get
            {
                double value = InitialReactivePower + ReactivePowerPerKv *
                    (SetVoltage - InitialSetVoltage);

                return Math.Min(Math.Max(
                    value, MinReactivePower), MaxReactivePower);
            }
        }

        /// <summary>
        /// Возвращает вклад генератора в напряжение узла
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
