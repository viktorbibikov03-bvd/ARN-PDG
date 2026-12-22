using System.Globalization;
using System.Resources;

namespace VrdoPdg.View
{
    /// <summary>
    /// Тексты интерфейса с сохранением существующих русских подписей
    /// </summary>
    internal static class UiText
    {
        /// <summary>
        /// Нейтральные ресурсы текстов интерфейса
        /// </summary>
        private static readonly ResourceManager _resources =
            new(typeof(UiText));

        /// <summary>
        /// Основной узел КП
        /// </summary>
        public static string MainNodeTitle =>
            _resources.GetString(nameof(MainNodeTitle),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Закрыть
        /// </summary>
        public static string Close =>
            _resources.GetString(nameof(Close),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Сохранить
        /// </summary>
        public static string Save =>
            _resources.GetString(nameof(Save),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// →
        /// </summary>
        public static string NodeArrow =>
            _resources.GetString(nameof(NodeArrow),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Смена основного узла сохраняется сразу.
        /// </summary>
        public static string MainNodeSaveHint =>
            _resources.GetString(nameof(MainNodeSaveHint),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// МТ не загружена: СКРМ проверяются по БД, генераторы указаны
        /// номером генератора
        /// </summary>
        public static string MegapointNotLoaded =>
            _resources.GetString(nameof(MegapointNotLoaded),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Объект не выбран
        /// </summary>
        public static string NoObjectSelected =>
            _resources.GetString(nameof(NoObjectSelected),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Изменения сохранены
        /// </summary>
        public static string ChangesSaved =>
            _resources.GetString(nameof(ChangesSaved),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Нет записей выбранного типа
        /// </summary>
        public static string NoEntriesOfSelectedType =>
            _resources.GetString(nameof(NoEntriesOfSelectedType),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// ›_  ПРОТОКОЛ РАСЧЁТА
        /// </summary>
        public static string ProtocolTitle =>
            _resources.GetString(nameof(ProtocolTitle),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Развернуть всё
        /// </summary>
        public static string ExpandAll =>
            _resources.GetString(nameof(ExpandAll),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Очистить
        /// </summary>
        public static string Clear =>
            _resources.GetString(nameof(Clear),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Все 0
        /// </summary>
        public static string AllTagsEmpty =>
            _resources.GetString(nameof(AllTagsEmpty),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Остановить
        /// </summary>
        public static string Stop =>
            _resources.GetString(nameof(Stop),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Запустить
        /// </summary>
        public static string Run =>
            _resources.GetString(nameof(Run),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Обязательные состояния СКРМ
        /// </summary>
        public static string MandatoryStatesTitle =>
            _resources.GetString(nameof(MandatoryStatesTitle),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Состояние на все 24 часа. Команды состояния smp_smzu.csv имеют
        /// приоритет.
        /// </summary>
        public static string MandatoryStatesHint =>
            _resources.GetString(nameof(MandatoryStatesHint),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// СКРМ — обязательные состояния
        /// </summary>
        public static string MandatoryStatesWindowTitle =>
            _resources.GetString(nameof(MandatoryStatesWindowTitle),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Развернуть всё, Свернуть всё
        /// </summary>
        public static string ToggleAll =>
            _resources.GetString(nameof(ToggleAll),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Остановка…
        /// </summary>
        public static string Stopping =>
            _resources.GetString(nameof(Stopping),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Выбрать файл
        /// </summary>
        public static string ChooseFile =>
            _resources.GetString(nameof(ChooseFile),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Заменить
        /// </summary>
        public static string ReplaceFile =>
            _resources.GetString(nameof(ReplaceFile),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Файл не выбран
        /// </summary>
        public static string NoFileSelected =>
            _resources.GetString(nameof(NoFileSelected),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// ТИП СКРМ
        /// </summary>
        public static string DeviceTypeHeader =>
            _resources.GetString(nameof(DeviceTypeHeader),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// УЗЕЛ / РЕАКТОР
        /// </summary>
        public static string NodeReactorHeader =>
            _resources.GetString(nameof(NodeReactorHeader),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// НАИМЕНОВАНИЕ
        /// </summary>
        public static string DeviceNameHeader =>
            _resources.GetString(nameof(DeviceNameHeader),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// ОБЯЗАТЕЛЬНОЕ СОСТОЯНИЕ
        /// </summary>
        public static string MandatoryStateHeader =>
            _resources.GetString(nameof(MandatoryStateHeader),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Снять обязательное состояние
        /// </summary>
        public static string RemoveMandatoryState =>
            _resources.GetString(nameof(RemoveMandatoryState),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// 00:00:00
        /// </summary>
        public static string EmptyElapsedTime =>
            _resources.GetString(nameof(EmptyElapsedTime),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// В энергосистеме нет контрольных пунктов
        /// </summary>
        public static string NoControlPoints =>
            _resources.GetString(nameof(NoControlPoints),
                CultureInfo.CurrentUICulture)!;

        /// <summary>
        /// Топология сети (*.csv)|*.csv
        /// </summary>
        public static string TopologyFileFilter =>
            _resources.GetString(nameof(TopologyFileFilter),
                CultureInfo.CurrentUICulture)!;
    }
}
