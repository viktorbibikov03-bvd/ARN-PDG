using System;

namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Модуль взаимодействия с ПО «Барс»: открывает МТ, считывает таблицы по
    /// часам, изменяет состояние и загрузку СКРМ и выполняет расчет
    /// установившегося режима
    /// </summary>
    /// <remarks>
    /// Все изменения параметров МТ, выполненные после выбора часа,
    /// запоминаются и могут быть отменены методами
    /// <see cref="UndoLastChange" /> и <see cref="UndoAllChanges" /> .
    /// </remarks>
    public interface IRastrAdapter : IDisposable
    {
        /// <summary>
        /// Открывает файл МТ. Ранее открытая МТ закрывается
        /// </summary>
        /// <param name="megapointPath">
        /// Путь к файлу МТ (*.mptsmz)
        /// </param>
        void Open(string megapointPath);

        /// <summary>
        /// Считывает перечень узлов, реакторов и генераторов открытой МТ с
        /// наименованиями
        /// </summary>
        /// <returns>
        /// Перечень объектов МТ
        /// </returns>
        MegapointCatalog ReadCatalog();

        /// <summary>
        /// Делает текущим заданный час МТ и рассчитывает его установившийся
        /// режим
        /// </summary>
        /// <param name="hour">
        /// Час суток
        /// </param>
        /// <returns>
        /// <c>true</c> , если расчет режима сошелся
        /// </returns>
        bool SelectHour(int hour);

        /// <summary>
        /// Рассчитывает установившийся режим текущего часа
        /// </summary>
        /// <returns>
        /// <c>true</c> , если расчет режима сошелся
        /// </returns>
        bool CalculateRegime();

        /// <summary>
        /// Возвращает расчетное напряжение в узле
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла
        /// </param>
        /// <returns>
        /// Напряжение, кВ, или <c>null</c> , если узел не найден или
        /// отключен
        /// </returns>
        double? GetNodeVoltage(int nodeNumber);

        /// <summary>
        /// Возвращает значения строки узла
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла
        /// </param>
        /// <returns>
        /// Значения строки узла или <c>null</c> , если узел не найден
        /// </returns>
        NodeState? GetNodeState(int nodeNumber);

        /// <summary>
        /// Возвращает состояние управляемого СКРМ
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла СКРМ
        /// </param>
        /// <returns>
        /// Состояние СКРМ или <c>null</c> , если узел не найден
        /// </returns>
        ControlledDeviceState? GetControlledDevice(int nodeNumber);

        /// <summary>
        /// Возвращает состояние коммутируемого СКРМ
        /// </summary>
        /// <param name="reactorNumber">
        /// Номер в таблице «Реакторы».
        /// </param>
        /// <returns>
        /// Состояние СКРМ или <c>null</c> , если реактор не найден.
        /// </returns>
        SwitchedDeviceState? GetSwitchedDevice(int reactorNumber);

        /// <summary>
        /// Возвращает состояние генератора
        /// </summary>
        /// <param name="generatorNumber">
        /// Номер генератора в таблице «Генераторы УР»
        /// </param>
        /// <returns>
        /// Состояние генератора или <c>null</c> , если генератор или его
        /// узел не найден
        /// </returns>
        GeneratorState? GetGenerator(int generatorNumber);

        /// <summary>
        /// Фиксирует загрузку управляемого СКРМ по реактивной мощности,
        /// задавая одинаковые верхний и нижний пределы реактивной мощности
        /// узла
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла СКРМ
        /// </param>
        /// <param name="reactivePower">
        /// Загрузка по реактивной мощности, Мвар
        /// </param>
        void SetControlledDeviceReactivePower(int nodeNumber,
            double reactivePower);

        /// <summary>
        /// Устанавливает напряжение управляемого СКРМ и восстанавливает
        /// доступный диапазон Q. Все три параметра составляют одно изменение
        /// для UndoLastChange.
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла СКРМ.
        /// </param>
        /// <param name="voltage">
        /// Заданное напряжение, кВ.
        /// </param>
        /// <param name="minReactivePower">
        /// Исходный нижний предел Q, Мвар.
        /// </param>
        /// <param name="maxReactivePower">
        /// Исходный верхний предел Q, Мвар.
        /// </param>
        void SetControlledDeviceVoltage(int nodeNumber, double voltage,
            double minReactivePower, double maxReactivePower);

        /// <summary>
        /// Задает состояние sta узла. true означает включено.
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла.
        /// </param>
        /// <param name="isOn">
        /// Новое состояние.
        /// </param>
        void SetControlledDeviceState(int nodeNumber, bool isOn);

        /// <summary>
        /// Изменяет состояние коммутируемого СКРМ
        /// </summary>
        /// <param name="reactorNumber">
        /// Номер в таблице «Реакторы»
        /// </param>
        /// <param name="isOn">
        /// Новое состояние: <c>true</c> — «Включено»
        /// </param>
        void SetSwitchedDeviceState(int reactorNumber, bool isOn);

        /// <summary>
        /// Изменяет заданное напряжение в узле
        /// </summary>
        /// <param name="nodeNumber">
        /// Номер узла
        /// </param>
        /// <param name="voltage">
        /// Заданное напряжение, кВ
        /// </param>
        void SetNodeSetVoltage(int nodeNumber, double voltage);

        /// <summary>
        /// Отменяет последнее изменение параметров МТ
        /// </summary>
        void UndoLastChange();

        /// <summary>
        /// Отменяет все изменения параметров МТ, выполненные после выбора
        /// часа
        /// </summary>
        void UndoAllChanges();
    }
}
