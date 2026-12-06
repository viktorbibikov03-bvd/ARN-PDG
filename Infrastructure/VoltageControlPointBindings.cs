using System;
using System.Collections.Generic;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Проверенные соответствия КП и VoltageControlPoint из Excel
    /// пользователя; все UID подтверждены присланным ответом API.
    /// </summary>
    internal static class VoltageControlPointBindings
    {
        /// <summary>
        /// UID по имени КП в базе; настройки приложения имеют приоритет.
        /// </summary>
        private static readonly Dictionary<string, string> Values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Барнаульская"] =
                "49bbccbf-f177-43e8-aaeb-a2d0e2867b4f",
            ["Иркутская"] =
                "1637d765-7754-470f-8908-990f6b25c0fd",
            ["Итатская"] =
                "6f8d225b-6d16-4751-9e70-b9300172ae59",
            ["Беловская ГРЭС"] =
                "4cc2b938-8ca7-4314-a925-ef9127c90fdd",
            ["Назаровская ГРЭС"] =
                "7f0d30d2-1ea2-4516-83f6-dae6fd15e6dc",
            ["Саяно-Шушенская ГЭС"] =
                "f98ce680-dea2-4c03-8057-6e0dca0326ae",
            ["Братская ГЭС"] =
                "eb3d3fc6-332b-44d6-b515-2ba8011efaa3",
            ["Абаканская"] =
                "1c0114d6-af74-4e40-bd68-27f0c0c85f2d",
            ["Ангара"] =
                "0c4ca59e-3f07-4ea0-b3fd-3b2bb616422e",
            ["Барабинская"] =
                "3a25fb90-9a7e-4e6e-87ec-dd66e995dac3",
            ["Братский ПП"] =
                "e6e2434d-861e-4e80-9644-3e5c5a8c6485",
            ["Камала-1"] =
                "e503b9ad-abdc-40f6-b5d0-4e363d372bdd",
            ["Красноярская"] =
                "c422e95b-a746-4989-8cdb-7b074fa7c09f",
            ["Ново-Анжерская"] =
                "2a0cde34-fc5e-41c3-a329-4db6bfb42389",
            ["Новокузнецкая"] =
                "8724b89a-8ef8-47a2-a8da-166ed1ceee9c",
            ["Рубцовская"] =
                "355cceda-9867-47cb-806b-4b3ae9e28b09",
            ["Тайшет"] =
                "f1813f5e-1a1f-4bec-b371-bdb205275966",
            ["Богучанская ГЭС"] =
                "d949b85a-bfe3-4007-bfed-02fa29762687",
            ["Усть-Илимская ГЭС"] =
                "36a4a407-4ecd-4d3f-8436-526b1cd98192",
            ["Юрга"] =
                "65e18fa4-0190-4cb8-93b8-d6a58b061ed4",
            ["БЦБК"] =
                "9042d722-8ccc-4f2c-a923-8e3bc7efcd38",
            ["Петровск-Забайкальская"] =
                "2b753694-f149-4d15-8cb0-bb7cec3c9f8f",
            ["Усть-Кут, СШ 220 кВ"] =
                "90ade054-ce1e-41ee-889e-934a04b07b3d",
            ["Мамакан"] =
                "920a4d9e-7dd5-4da3-ac27-917c2e958db9",
            ["Нижнеангарская, СШ 220 кВ"] =
                "5749ce9b-ed9b-4754-87bd-dd31cf80f54d",
            ["Усть-Илимская ГЭС, СШ 220 кВ"] =
                "75493b31-1dea-4dd1-bbcd-00bd3d14ead0"
        };

        /// <summary>
        /// Возвращает UID из подтвержденного соответствия Excel.
        /// </summary>
        /// <param name="name">
        /// Имя КП из базы данных приложения.
        /// </param>
        /// <returns>
        /// UID объекта API или null, если соответствие не задано.
        /// </returns>
        internal static string? GetUid(string name)
        {
            return Values.TryGetValue(name.Trim(), out string? uid)
                ? uid : null;
        }
    }
}
