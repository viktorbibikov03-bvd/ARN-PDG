using System;
using System.Collections.Generic;
using System.Globalization;

namespace VrdoPdg.View
{
    /// <summary>
    /// Форматирование текстов интерфейса
    /// </summary>
    internal static class TextFormat
    {
        /// <summary>
        /// Форматирует прошедшее время как ЧЧ:ММ:СС без сброса часов в сутки.
        /// </summary>
        /// <param name="duration">
        /// Прошедшее время расчета.
        /// </param>
        /// <returns>
        /// Время с двузначными минутами и секундами.
        /// </returns>
        public static string ElapsedTime(TimeSpan duration)
        {
            int hours = duration.Days * 24 + duration.Hours;
            return hours.ToString("D2", CultureInfo.InvariantCulture) + ":"
                + duration.Minutes.ToString("D2",
                CultureInfo.InvariantCulture) + ":"
                + duration.Seconds.ToString("D2",
                CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Форматирует длительность с русскими формами часов, минут и секунд.
        /// </summary>
        /// <param name="duration">
        /// Время завершенного или остановленного расчета.
        /// </param>
        /// <returns>
        /// Например, «8 минут 43 секунды» или «1 час 2 минуты 0 секунд».
        /// </returns>
        public static string Duration(TimeSpan duration)
        {
            List<string> parts = new List<string>();
            int hours = duration.Days * 24 + duration.Hours;
            if (hours > 0)
            {
                parts.Add(Plural(hours, "час", "часа", "часов"));
            }

            if (duration.Minutes > 0)
            {
                parts.Add(Plural(duration.Minutes, "минута", "минуты",
                    "минут"));
            }

            parts.Add(Plural(duration.Seconds, "секунда", "секунды",
                "секунд"));
            return string.Join(" ", parts);
        }

        /// <summary>
        /// Возвращает число со словом в нужной форме, например «1 запись», «3
        /// записи», «5 записей».
        /// </summary>
        /// <param name="count">
        /// Число.
        /// </param>
        /// <param name="one">
        /// Форма для 1.
        /// </param>
        /// <param name="few">
        /// Форма для 2–4.
        /// </param>
        /// <param name="many">
        /// Форма для 5–20.
        /// </param>
        /// <returns>
        /// Строка с числом и словом.
        /// </returns>
        public static string Plural(int count, string one, string few,
            string many)
        {
            int lastTwoDigits = count % 100;
            int lastDigit = count % 10;
            string word;
            if (lastTwoDigits >= 11 && lastTwoDigits <= 14)
            {
                word = many;
            }
            else if (lastDigit == 1)
            {
                word = one;
            }
            else if (lastDigit >= 2 && lastDigit <= 4)
            {
                word = few;
            }
            else
            {
                word = many;
            }

            return count + " " + word;
        }
    }
}
