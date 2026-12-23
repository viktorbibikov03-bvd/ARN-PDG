using System.Collections.Generic;

namespace VrdoPdg.Tests.Fakes
{
    /// <summary>
    /// Коммутируемое СКРМ тестовой модели режима: включение изменяет
    /// напряжение на заданную величину
    /// </summary>
    /// <remarks>
    /// Создает коммутируемое СКРМ
    /// </remarks>
    /// <param name="isOn">Исходное состояние</param>
    /// <param name="switchOnEffect">Изменение напряжения при
    /// включении, кВ</param>
    /// <param name="nodes">Узлы, напряжение в которых зависит от СКРМ</param>
    internal sealed class FakeSwitchedDevice(
        bool isOn, double switchOnEffect, params int[] nodes)
    {
        /// <summary>
        /// Узлы, напряжение в которых зависит от СКРМ
        /// </summary>
        private readonly HashSet<int> _nodes = [.. nodes];

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; set; } = isOn;

        /// <summary>
        /// Исходное состояние
        /// </summary>
        public bool InitialIsOn { get; } = isOn;

        /// <summary>
        /// Изменение напряжения при включении, кВ
        /// </summary>
        public double SwitchOnEffect { get; } = switchOnEffect;

        /// <summary>
        /// Номинальная мощность, Мвар
        /// </summary>
        public double NominalPower { get; set; } = 180;

        /// <summary>
        /// Возвращает вклад СКРМ в напряжение узла
        /// </summary>
        /// <param name="nodeNumber">Номер узла</param>
        /// <returns>Изменение напряжения, кВ</returns>
        public double GetEffect(int nodeNumber)
        {
            if (!_nodes.Contains(nodeNumber) || IsOn == InitialIsOn)
            {
                return 0;
            }

            return IsOn
                ? SwitchOnEffect
                : -SwitchOnEffect;
        }
    }
}
