using System;

namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Пределы реактивной мощности, Мвар
    /// </summary>
    /// <remarks>
    /// Создает пределы реактивной мощности.
    /// </remarks>
    /// <param name="min">Нижний предел, Мвар</param>
    /// <param name="max">Верхний предел, Мвар</param>
    public readonly struct ReactivePowerLimits(double min, double max)
        : IEquatable<ReactivePowerLimits>
    {

        /// <summary>
        /// Нижний предел реактивной мощности, Мвар
        /// </summary>
        public double Min { get; } = min;

        /// <summary>
        /// Верхний предел реактивной мощности, Мвар
        /// </summary>
        public double Max { get; } = max;

        /// <summary>
        /// Ширина диапазона регулирования, Мвар
        /// </summary>
        public double Range => Max - Min;

        /// <summary>
        /// Сравнивает нижний и верхний пределы двух диапазонов
        /// </summary>
        /// <param name="other">Диапазон для сравнения</param>
        /// <returns>Признак равенства пределов</returns>
        public bool Equals(ReactivePowerLimits other)
        {
            return Min.Equals(other.Min) && Max.Equals(other.Max);
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is ReactivePowerLimits other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(Min, Max);
        }

        /// <summary>
        /// Проверяет равенство пределов диапазонов
        /// </summary>
        /// <param name="left">Первый диапазон</param>
        /// <param name="right">Второй диапазон</param>
        /// <returns>Признак равенства пределов</returns>
        public static bool operator ==(ReactivePowerLimits left,
            ReactivePowerLimits right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Проверяет различие пределов диапазонов
        /// </summary>
        /// <param name="left">Первый диапазон</param>
        /// <param name="right">Второй диапазон</param>
        /// <returns>Признак различия пределов</returns>
        public static bool operator !=(ReactivePowerLimits left,
            ReactivePowerLimits right)
        {
            return !left.Equals(right);
        }
    }
}
