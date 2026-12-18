using System;

namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// СКРМ, используемые алгоритмом для регулирования напряжения
    /// </summary>
    public sealed class Device
    {
        /// <summary>
        /// Наименование типа «Управляемые»
        /// </summary>
        public const string Controlled = "Управляемые";

        /// <summary>
        /// Наименование типа «Коммутируемые»
        /// </summary>
        public const string Switched = "Коммутируемые";

        /// <summary>
        /// Наименование типа «Генераторы»
        /// </summary>
        public const string Generator = "Генераторы";

        /// <summary>
        /// Наименование вида коммутируемого СКРМ «Реактор»
        /// </summary>
        public const string Reactor = "Реактор";

        /// <summary>
        /// Наименование вида коммутируемого СКРМ «БСК»
        /// </summary>
        public const string CapacitorBank = "БСК";

        /// <summary>
        /// Создает СКРМ
        /// </summary>
        /// <param name="id">Код СКРМ в БД</param>
        /// <param name="type">Тип СКРМ</param>
        /// <param name="name">Наименование СКРМ</param>
        /// <param name="number">Номер СКРМ в МТ</param>
        /// <param name="switchedKind">Вид коммутируемого СКРМ</param>
        public Device(int id, DeviceType type, string name, int number,
            SwitchedDeviceKind? switchedKind)
        {
            if (type == DeviceType.Switched && switchedKind == null)
            {
                throw new ArgumentException(
                    "Для коммутируемого СКРМ должен быть задан вид",
                    nameof(switchedKind));
            }

            Id = id;
            Type = type;
            Name = name ?? string.Empty;
            Number = number;
            SwitchedKind = type == DeviceType.Switched ? switchedKind : null;
        }

        /// <summary>
        /// Код СКРМ в БД
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Тип СКРМ
        /// </summary>
        public DeviceType Type { get; }

        /// <summary>
        /// Наименование СКРМ
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Номер СКРМ в МТ: номер узла для управляемых СКРМ, номер реактора
        /// для коммутируемых СКРМ, номер генератора для генераторов
        /// </summary>
        public int Number { get; }

        /// <summary>
        /// Вид коммутируемого СКРМ (реактор или БСК); для остальных типов не
        /// задан
        /// </summary>
        public SwitchedDeviceKind? SwitchedKind { get; }

        /// <summary>
        /// Признак БСК
        /// </summary>
        public bool IsCapacitorBank => SwitchedKind == SwitchedDeviceKind.
            CapacitorBank;

        /// <summary>
        /// Наименование типа СКРМ
        /// </summary>
        public string TypeName => GetTypeName(Type);

        /// <summary>
        /// Подпись номера с номером, например «узел 6269» или «реактор 7».
        /// </summary>
        public string NumberText => GetNumberCaption(Type) + " "
            + Number;

        /// <summary>
        /// Возвращает наименование СКРМ с номером в МТ
        /// </summary>
        /// <returns>Строка вида
        /// «Р-1 ПС 500 кВ Барнаульская (реактор 9)»</returns>
        public override string ToString()
        {
            return Name + " (" + NumberText + ")";
        }

        /// <summary>
        /// Возвращает наименование типа СКРМ
        /// </summary>
        /// <param name="type">Тип СКРМ</param>
        /// <returns>Наименование типа СКРМ</returns>
        public static string GetTypeName(DeviceType type)
        {
            switch (type)
            {
                case DeviceType.Controlled:
                {
                    return Controlled;
                }
                case DeviceType.Switched:
                {
                    return Switched;
                }
                case DeviceType.Generator:
                {
                    return Generator;
                }
                default:
                {
                    throw new ArgumentOutOfRangeException(nameof(type), type,
                        "Неизвестный тип СКРМ");
                }

            }
        }

        /// <summary>
        /// Определяет тип СКРМ по наименованию.
        /// </summary>
        /// <param name="name">Наименование типа СКРМ</param>
        /// <param name="type">Тип СКРМ</param>
        /// <returns><c>true</c>, если наименование распознано</returns>
        public static bool TryParseType(string? name, out DeviceType type)
        {
            switch (name)
            {
                case Controlled:
                {
                    type = DeviceType.Controlled;
                    return true;
                }
                case Switched:
                {
                    type = DeviceType.Switched;
                    return true;
                }
                case Generator:
                {
                    type = DeviceType.Generator;
                    return true;
                }
                default:
                {
                    type = DeviceType.Controlled;
                    return false;
                }

            }
        }

        /// <summary>
        /// Определяет вид коммутируемого СКРМ по наименованию.
        /// </summary>
        /// <param name="name">Наименование вида</param>
        /// <param name="kind">Вид коммутируемого СКРМ</param>
        /// <returns><c>true</c>, если наименование распознано</returns>
        public static bool TryParseKind(string? name,
            out SwitchedDeviceKind kind)
        {
            switch (name)
            {
                case Reactor:
                {
                    kind = SwitchedDeviceKind.Reactor;
                    return true;
                }
                case CapacitorBank:
                {
                    kind = SwitchedDeviceKind.CapacitorBank;
                    return true;
                }
                default:
                {
                    kind = SwitchedDeviceKind.Reactor;
                    return false;
                }
            }
        }

        /// <summary>
        /// Возвращает подпись номера СКРМ в МТ: «узел», «реактор» или
        /// «генератор».
        /// </summary>
        /// <param name="type">Тип СКРМ</param>
        /// <returns>Подпись номера</returns>
        public static string GetNumberCaption(DeviceType type)
        {
            switch (type)
            {
                case DeviceType.Controlled:
                {
                    return "узел";
                }
                case DeviceType.Switched:
                {
                    return "реактор";
                }
                default:
                {
                    return "генератор";
                }
            }
        }
    }
}
