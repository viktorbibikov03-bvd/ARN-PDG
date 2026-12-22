using System.Globalization;
using VrdoPdg.View.Layout;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.View.Controls
{
    /// <summary>
    /// Столбец таблицы по часам: столбец «Час» или столбец значения КП из
    /// схемы таблиц
    /// </summary>
    /// <remarks>
    /// Создает столбец
    /// </remarks>
    /// <param name="controlPoint">КП; <c>null</c> для столбца «Час»</param>
    /// <param name="group">Раздел КП; <c>null</c> для столбца «Час»</param>
    /// <param name="source">Столбец схемы таблиц; <c>null</c> для
    /// столбца «Час»</param>
    internal sealed class HourlyColumn(HourlyLayoutControlPoint? controlPoint,
        HourlyLayoutGroup? group, HourlyLayoutColumn? source)
    {

        /// <summary>
        /// КП; <c>null</c> для столбца «Час»
        /// </summary>
        public HourlyLayoutControlPoint? ControlPoint { get; } = controlPoint;

        /// <summary>
        /// Раздел КП; <c>null</c> для столбца «Час»
        /// </summary>
        public HourlyLayoutGroup? Group { get; } = group;

        /// <summary>
        /// Столбец схемы таблиц; <c>null</c> для столбца «Час»
        /// </summary>
        public HourlyLayoutColumn? Source { get; } = source;

        /// <summary>
        /// Признак столбца «Час»
        /// </summary>
        public bool IsHour => Source == null;

        /// <summary>
        /// Номер в нижней строке заголовка. Для столбца загрузки управляемого
        /// СКРМ номер не выводится: он относится к столбцу заданного
        /// напряжения слева, как в файле «Анализ.xlsx»
        /// </summary>
        public string NumberText => Source == null ||
            Source.Kind == HourlyLayoutColumnKind.ReactivePower
                ? string.Empty
                : Source.Number.ToString(CultureInfo.CurrentCulture);

        /// <summary>
        /// Подсказка к столбцу: КП, раздел и объект МТ
        /// </summary>
        public string Description
        {
            get
            {
                if (Source == null || ControlPoint == null)
                {
                    return string.Empty;
                }

                string prefix = ControlPoint.Name + " · " +
                    Group?.Caption + " · ";
                switch (Source.Kind)
                {
                    case HourlyLayoutColumnKind.BusVoltage:
                        {
                            return prefix + "напряжение узла " +
                                Source.Number + " (vras)";
                        }
                    case HourlyLayoutColumnKind.SetVoltage:
                        {
                            return prefix + "заданное напряжение узла " +
                                Source.Number + " (vzd)";
                        }
                    case HourlyLayoutColumnKind.ReactivePower:
                        {
                            return prefix + "загрузка узла " +
                                Source.Number + " (qmin), Мвар";
                        }
                    case HourlyLayoutColumnKind.Reactor:
                        {
                            return prefix + "реактор " + Source.Number;
                        }
                    default:
                        {
                            return prefix +
                                "заданное напряжение генератора, узел " +
                                Source.Number + " (vzd)";
                        }
                }
            }
        }
    }
}
