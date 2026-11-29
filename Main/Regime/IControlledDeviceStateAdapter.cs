namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Изменение состояния узла управляемого СКРМ с поддержкой отмены
    /// </summary>
    public interface IControlledDeviceStateAdapter
    {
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
    }
}
