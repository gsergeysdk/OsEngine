/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Candles.Series;
using OsEngine.Entity;
using OsEngine.Indicators;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Connectors;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Tester;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Attributes;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.Robots.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

/*

Трендовушка на пробое боллинджера. С фильтром по стадии отклонения фьючерса от базы.

Рассчитана на рынок фьючерсов на акции MOEX

Индикаторы
Bollinger

ВХОД в позицию
Пересечение верхней или нижней линии боллинджера

Выход из позиции
Пересечение обратной стороны канала боллинджера

Стоп (по умолчанию выключен)
Stop loss by reverse line - стоп-маркет по уровню выхода (обратная сторона канала с учётом K), ставится один раз при входе
Trailing stop by reverse line - каждую свечу стоп подтягивается к уровню выхода, только в сторону позиции
Trailing stop in loss zone - подтягивать стоп, даже пока уровень выхода хуже цены входа. Без него трейлинг начинается с безубытка

Частичная фиксация (группа "Take profit", свой набор для каждой стороны), режим "Long take profit mode"
("Short take profit mode"): Off / Once / Ladder. Когда свеча фьючерса закрылась с прибылью от цены входа не меньше уровня,
по рынку (айсбергом "Iceberg orders count") закрывается "Long take profit part %" ("Short take profit part %") от оставшегося объёма:
- Once - один раз за позицию, уровень "Long take profit %" ("Short take profit %");
- Ladder - лестница: первая ступень на "... take profit %", каждая следующая выше на "... take profit step %"
  (10% и шаг 5% - ступени 10%, 15%, 20%, ...). За свечу закрывается не больше одной ступени; если цена
  перескочила несколько уровней, следующие ступени закрываются на следующих свечах, пока прибыль выше их.
Выход по каналу и по экспирации важнее фиксации. Остаток живёт по обычным правилам: тот же выход и стоп
(после фиксации стоп восстанавливается на прежнем уровне). "... take profit %" = 0 - фиксация выключена.
Если доля от остатка округляется до 0 контрактов, фиксация не выполняется.
Число ступеней хранится в комментарии позиции ("TpSteps=N").

Фильтр на вход. Рэнкинг раздвижек
Считаем по каждому инструменту раздвижку в %. И делим ренкинг на 2 части. Самые дальние и самые ближние.
Самые дальние - можно только шорт. Их и так спекулянты перекупили
Самые ближние - можно только лонг. Их и так спекулянты перепродали

Фильтр на вход. Флет по коэффициенту эффективности Кауфмана (группа "Flat filter", по умолчанию выключен)
ER = |Close - Close "ER Length" свечей назад| / сумма |изменений Close| за те же свечи. 1 - прямой тренд, 0 - шум.
Считается по свечам фьючерса, у каждого контракта своя история. ER ниже "ER Threshold" - флет:
- ReduceVolume - объём нового входа умножается на "Flat volume multiplier";
- BlockEntry - новые входы запрещены.
Открытые позиции сопровождаются как обычно, объём и выходы у них не меняются.
"ER Source": Security - ER торгуемого фьючерса, MarketAverage - среднее ER ближайших фьючерсов по всем
инструментам с включённым "Trade security".
"ER Update regime":
- OncePerDay - по последней будней свече 10:00-18:30 до начала текущего дня: весь день значение одно и то же;
- EveryCandle - по свечам до сигнальной. Сигнальная не входит, чтобы результат не зависел от порядка
  прихода свечей по инструментам.
Если ER посчитать нельзя (мало свечей, данные старше 5 дней, есть меньше чем у половины инструментов),
вход идёт обычным объёмом. Значение ER на входе пишется в сигнал открытия позиции ("ER=0.087").

"No entries in crisis periods" (только тестер и оптимизатор, по умолчанию выключен) - новые позиции не открываются
в феврале-марте 2020 и феврале-марте 2022, чтобы редкие обвалы не искажали сравнение настроек.
Позиции, открытые раньше, сопровождаются как обычно.

*/

namespace OsEngine.Robots.SDKRobots
{
    [Bot("SDKFuturesBollinger")]
    public class SDKFuturesBollinger : BotPanel
    {
        BotTabSimple _base1;
        BotTabScreener _futs1;

        BotTabSimple _base2;
        BotTabScreener _futs2;

        BotTabSimple _base3;
        BotTabScreener _futs3;

        BotTabSimple _base4;
        BotTabScreener _futs4;

        BotTabSimple _base5;
        BotTabScreener _futs5;

        BotTabSimple _base6;
        BotTabScreener _futs6;

        BotTabSimple _base7;
        BotTabScreener _futs7;

        BotTabSimple _base8;
        BotTabScreener _futs8;

        BotTabSimple _base9;
        BotTabScreener _futs9;

        BotTabSimple _base10;
        BotTabScreener _futs10;

        // Basic settings
        private StrategyParameterString _regime;
        private StrategyParameterInt _icebergCount;
        private StrategyParameterBool _noEntriesInCrisis;

        // GetVolume settings
        private StrategyParameterString _volumeType;
        private StrategyParameterDecimal _volume;
        private StrategyParameterString _tradeAssetInPortfolio;

        // Indicator settings
        private StrategyParameterInt _bollingerLength;
        private StrategyParameterDecimal _bollingerDeviation;
        public StrategyParameterInt _maFilterLength;
        public StrategyParameterDecimal _maThressholdValue;

        private StrategyParameterDecimal _closeAtExpirationDays;
        private StrategyParameterDecimal _closeByReverseLineK;
        private StrategyParameterBool _stopByReverseLine;
        private StrategyParameterBool _trailingStop;
        private StrategyParameterBool _trailingStopInLoss;

        // Частичная фиксация по сторонам: режим, прибыль в % от цены входа, шаг лестницы
        // и доля закрываемого объёма от оставшегося
        private StrategyParameterString _longTakeProfitMode;
        private StrategyParameterDecimal _longTakeProfitPercent;
        private StrategyParameterDecimal _longTakeProfitStep;
        private StrategyParameterDecimal _longTakeProfitPart;
        private StrategyParameterString _shortTakeProfitMode;
        private StrategyParameterDecimal _shortTakeProfitPercent;
        private StrategyParameterDecimal _shortTakeProfitStep;
        private StrategyParameterDecimal _shortTakeProfitPart;

        // Фильтр флета по коэффициенту эффективности (ER)
        private StrategyParameterString _flatFilterRegime;
        private StrategyParameterInt _erLength;
        private StrategyParameterDecimal _erThreshold;
        private StrategyParameterDecimal _flatVolumeMultiplier;
        private StrategyParameterString _erSource;
        private StrategyParameterString _erUpdateRegime;

        private StrategyParameterString _contangoFilterRegime;
        private StrategyParameterInt _contangoFilterCountSecurities;
        private StrategyParameterInt _contangoStageToTradeLong;
        private StrategyParameterInt _contangoStageToTradeShort;
        private StrategyParameterDecimal _contangoCoefficient1;
        private StrategyParameterDecimal _contangoCoefficient2;
        private StrategyParameterDecimal _contangoCoefficient3;
        private StrategyParameterDecimal _contangoCoefficient4;
        private StrategyParameterDecimal _contangoCoefficient5;
        private StrategyParameterDecimal _contangoCoefficient6;
        private StrategyParameterDecimal _contangoCoefficient7;
        private StrategyParameterDecimal _contangoCoefficient8;
        private StrategyParameterDecimal _contangoCoefficient9;
        private StrategyParameterDecimal _contangoCoefficient10;

        private StrategyParameterBool _tradeRegimeSecurity1;
        private StrategyParameterBool _tradeRegimeSecurity2;
        private StrategyParameterBool _tradeRegimeSecurity3;
        private StrategyParameterBool _tradeRegimeSecurity4;
        private StrategyParameterBool _tradeRegimeSecurity5;
        private StrategyParameterBool _tradeRegimeSecurity6;
        private StrategyParameterBool _tradeRegimeSecurity7;
        private StrategyParameterBool _tradeRegimeSecurity8;
        private StrategyParameterBool _tradeRegimeSecurity9;
        private StrategyParameterBool _tradeRegimeSecurity10;

        private bool CanTradeThisSecurity(string securityName)
        {
            if (this.TabsSimple[0].Security != null
                   && this.TabsSimple[0].Security.Name == securityName)
            {
                return _tradeRegimeSecurity1.ValueBool;
            }
            if (this.TabsSimple[1].Security != null
                && this.TabsSimple[1].Security.Name == securityName)
            {
                return _tradeRegimeSecurity2.ValueBool;
            }
            if (this.TabsSimple[2].Security != null
                && this.TabsSimple[2].Security.Name == securityName)
            {
                return _tradeRegimeSecurity3.ValueBool;
            }
            if (this.TabsSimple[3].Security != null
                && this.TabsSimple[3].Security.Name == securityName)
            {
                return _tradeRegimeSecurity4.ValueBool;
            }
            if (this.TabsSimple[4].Security != null
                && this.TabsSimple[4].Security.Name == securityName)
            {
                return _tradeRegimeSecurity5.ValueBool;
            }
            if (this.TabsSimple[5].Security != null
               && this.TabsSimple[5].Security.Name == securityName)
            {
                return _tradeRegimeSecurity6.ValueBool;
            }
            if (this.TabsSimple[6].Security != null
               && this.TabsSimple[6].Security.Name == securityName)
            {
                return _tradeRegimeSecurity7.ValueBool;
            }
            if (this.TabsSimple[7].Security != null
                && this.TabsSimple[7].Security.Name == securityName)
            {
                return _tradeRegimeSecurity8.ValueBool;
            }
            if (this.TabsSimple[8].Security != null
                && this.TabsSimple[8].Security.Name == securityName)
            {
                return _tradeRegimeSecurity9.ValueBool;
            }
            if (this.TabsSimple[9].Security != null
                && this.TabsSimple[9].Security.Name == securityName)
            {
                return _tradeRegimeSecurity10.ValueBool;
            }
            return false;
        }

        // Trade periods
        private NonTradePeriods _tradePeriodsSettings;
        private StrategyParameterButton _tradePeriodsShowDialogButton;
        private void _tradePeriodsShowDialogButton_UserClickOnButtonEvent()
        {
            _tradePeriodsSettings.ShowDialog();
        }

        // Auto connection securities

        private StrategyParameterString _deployConnector;
        private StrategyParameterString _portfolioNum;
        private StrategyParameterString _testerDeployTimeFrame;

        public SDKFuturesBollinger(string name, StartProgram startProgram) : base(name, startProgram)
        {
            // non trade periods
            _tradePeriodsSettings = new NonTradePeriods(name);

            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod1Start = new TimeOfDay() { Hour = 0, Minute = 0 };
            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod1End = new TimeOfDay() { Hour = 10, Minute = 05 };
            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod1OnOff = true;

            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod2Start = new TimeOfDay() { Hour = 13, Minute = 54 };
            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod2End = new TimeOfDay() { Hour = 14, Minute = 6 };
            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod2OnOff = false;

            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod3Start = new TimeOfDay() { Hour = 18, Minute = 30 };
            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod3End = new TimeOfDay() { Hour = 24, Minute = 00 };
            _tradePeriodsSettings.NonTradePeriodGeneral.NonTradePeriod3OnOff = true;

            _tradePeriodsSettings.TradeInSunday = false;
            _tradePeriodsSettings.TradeInSaturday = false;

            _tradePeriodsSettings.Load();

            // Basic settings
            _regime = CreateParameter("Regime base", "Off", new[] { "Off", "On", "OnlyLong", "OnlyShort" }, "Base");

            _icebergCount = CreateParameter("Iceberg orders count", 1, 1, 3, 1, "Base");
            _tradePeriodsShowDialogButton = CreateParameterButton("Non trade periods", "Base");
            _tradePeriodsShowDialogButton.UserClickOnButtonEvent += _tradePeriodsShowDialogButton_UserClickOnButtonEvent;

            if (startProgram == StartProgram.IsTester
                || startProgram == StartProgram.IsOsOptimizer)
            {
                _noEntriesInCrisis = CreateParameter("No entries in crisis periods", false, "Base");
            }

            _bollingerLength = CreateParameter("Bollinger Length", 230, 40, 300, 10, "Base");
            _bollingerDeviation = CreateParameter("Bollinger deviation", 2.1m, 0.5m, 4, 0.1m, "Base");
            _maFilterLength = CreateParameter("MA filter length", 200, 100, 500, 10, "Base");
            _maThressholdValue = CreateParameter("MA thresshold value (percent)", 0.1m, 0m, 1m, 0.01m, "Base");

            _closeAtExpirationDays = CreateParameter("Close before expiration days", 3.1m, 1, 4, 0.1m, "Base");
            _closeByReverseLineK = CreateParameter("Close level from center to reverse line K", 1m, 0m, 1m, 0.1m, "Base");
            _stopByReverseLine = CreateParameter("Stop loss by reverse line", false, "Base");
            _trailingStop = CreateParameter("Trailing stop by reverse line", false, "Base");
            _trailingStopInLoss = CreateParameter("Trailing stop in loss zone", false, "Base");

            // Частичная фиксация. "... take profit %" = 0 или режим Off - выключена
            _longTakeProfitMode = CreateParameter("Long take profit mode", "Off", new[] { "Off", "Once", "Ladder" }, "Take profit");
            _longTakeProfitPercent = CreateParameter("Long take profit %", 10m, 0m, 50m, 1m, "Take profit");
            _longTakeProfitStep = CreateParameter("Long take profit step %", 5m, 1m, 50m, 1m, "Take profit");
            _longTakeProfitPart = CreateParameter("Long take profit part %", 50m, 10m, 100m, 10m, "Take profit");
            _shortTakeProfitMode = CreateParameter("Short take profit mode", "Off", new[] { "Off", "Once", "Ladder" }, "Take profit");
            _shortTakeProfitPercent = CreateParameter("Short take profit %", 10m, 0m, 50m, 1m, "Take profit");
            _shortTakeProfitStep = CreateParameter("Short take profit step %", 5m, 1m, 50m, 1m, "Take profit");
            _shortTakeProfitPart = CreateParameter("Short take profit part %", 50m, 10m, 100m, 10m, "Take profit");

            // Фильтр флета по коэффициенту эффективности (ER)
            _flatFilterRegime = CreateParameter("Flat filter regime", "Off", new[] { "Off", "ReduceVolume", "BlockEntry" }, "Flat filter");
            _erLength = CreateParameter("ER Length", 120, 20, 500, 20, "Flat filter");
            _erThreshold = CreateParameter("ER Threshold", 0.1m, 0.05m, 0.2m, 0.01m, "Flat filter");
            _flatVolumeMultiplier = CreateParameter("Flat volume multiplier", 0.5m, 0.1m, 1m, 0.1m, "Flat filter");
            _erSource = CreateParameter("ER Source", "MarketAverage", new[] { "Security", "MarketAverage" }, "Flat filter");
            _erUpdateRegime = CreateParameter("ER Update regime", "OncePerDay", new[] { "OncePerDay", "EveryCandle" }, "Flat filter");

            // GetVolume settings
            _volumeType = CreateParameter("Volume type", "Deposit percent", new[] { "Contracts", "Contract currency", "Deposit percent" }, "Base");
            _volume = CreateParameter("Volume", 15, 1.0m, 50, 4, "Base");
            _tradeAssetInPortfolio = CreateParameter("Asset in portfolio", "Prime", "Base");

            _contangoFilterRegime = CreateParameter("Contango filter regime", "On_MOEXStocksAuto", new[] { "Off", "On_MOEXStocksAuto", "On_Manual" }, "Contango");
            _contangoFilterCountSecurities = CreateParameter("Contango filter count securities", 5, 1, 2, 1, "Contango");
            _contangoStageToTradeLong = CreateParameter("Contango stage to trade Long", 1, 1, 2, 1, "Contango");
            _contangoStageToTradeShort = CreateParameter("Contango stage to trade Short", 2, 1, 2, 1, "Contango");

            _contangoCoefficient1 = CreateParameter("Manual coeff 1", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient2 = CreateParameter("Manual coeff 2", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient3 = CreateParameter("Manual coeff 3", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient4 = CreateParameter("Manual coeff 4", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient5 = CreateParameter("Manual coeff 5", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient6 = CreateParameter("Manual coeff 6", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient7 = CreateParameter("Manual coeff 7", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient8 = CreateParameter("Manual coeff 8", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient9 = CreateParameter("Manual coeff 9", 1, 1.0m, 50, 4, "Contango");
            _contangoCoefficient10 = CreateParameter("Manual coeff 10", 1, 1.0m, 50, 4, "Contango");

            StrategyParameterButton buttonShowContango = CreateParameterButton("Show contango", "Contango");
            buttonShowContango.UserClickOnButtonEvent += ButtonShowContango_UserClickOnButtonEvent;

            _tradeRegimeSecurity1 = CreateParameter("Trade security 1", true, "Trade securities");
            _tradeRegimeSecurity2 = CreateParameter("Trade security 2", true, "Trade securities");
            _tradeRegimeSecurity3 = CreateParameter("Trade security 3", true, "Trade securities");
            _tradeRegimeSecurity4 = CreateParameter("Trade security 4", true, "Trade securities");
            _tradeRegimeSecurity5 = CreateParameter("Trade security 5", true, "Trade securities");
            _tradeRegimeSecurity6 = CreateParameter("Trade security 6", true, "Trade securities");
            _tradeRegimeSecurity7 = CreateParameter("Trade security 7", true, "Trade securities");
            _tradeRegimeSecurity8 = CreateParameter("Trade security 8", false, "Trade securities");
            _tradeRegimeSecurity9 = CreateParameter("Trade security 9", false, "Trade securities");
            _tradeRegimeSecurity10 = CreateParameter("Trade security 10", false, "Trade securities");

            // Auto Securities

            if(startProgram == StartProgram.IsOsTrader)
            {
                _deployConnector = CreateParameter("Deploy connector", "TInvest", new[] { "TInvest", "Transaq", "FinamGrpc" }, "Auto deploy");
                _portfolioNum = CreateParameter("Portfolio number", "", "Auto deploy");
                StrategyParameterButton buttonAutoDeploy = CreateParameterButton("Deploy standard securities", "Auto deploy");
                buttonAutoDeploy.UserClickOnButtonEvent += ButtonAutoDeploy_UserClickOnButtonEvent;
            }

            if (startProgram != StartProgram.IsOsTrader)
            {
                _testerDeployTimeFrame = CreateParameter("Tester deploy time frame", "Min15",
                    new[] { "Min1", "Min2", "Min3", "Min5", "Min10", "Min15", "Min20", "Min30", "Min45", "Hour1" }, "Auto deploy");

                StrategyParameterButton buttonAutoDeployTester = CreateParameterButton("Deploy tester securities", "Auto deploy");
                buttonAutoDeployTester.UserClickOnButtonEvent += ButtonAutoDeployTester_UserClickOnButtonEvent;
            }

            // Source creation

            _base1 = TabCreate<BotTabSimple>();
            _base1.CandleFinishedEvent += _base1_CandleFinishedEvent;
            _futs1 = TabCreate<BotTabScreener>();
            _futs1.CandleFinishedEvent += _futs1_CandleFinishedEvent;
            CreateIndicators(_base1, _futs1); 

            _base2 = TabCreate<BotTabSimple>();
            _base2.CandleFinishedEvent += _base2_CandleFinishedEvent; 
            _futs2 = TabCreate<BotTabScreener>();
            _futs2.CandleFinishedEvent += _futs2_CandleFinishedEvent;
            CreateIndicators(_base2, _futs2);

            _base3 = TabCreate<BotTabSimple>();
            _base3.CandleFinishedEvent += _base3_CandleFinishedEvent;
            _futs3 = TabCreate<BotTabScreener>();
            _futs3.CandleFinishedEvent += _futs3_CandleFinishedEvent;
            CreateIndicators(_base3, _futs3);

            _base4 = TabCreate<BotTabSimple>();
            _base4.CandleFinishedEvent += _base4_CandleFinishedEvent; 
            _futs4 = TabCreate<BotTabScreener>();
            _futs4.CandleFinishedEvent += _futs4_CandleFinishedEvent;
            CreateIndicators(_base4, _futs4);

            _base5 = TabCreate<BotTabSimple>();
            _base5.CandleFinishedEvent += _base5_CandleFinishedEvent; 
            _futs5 = TabCreate<BotTabScreener>();
            _futs5.CandleFinishedEvent += _futs5_CandleFinishedEvent;
            CreateIndicators(_base5, _futs5);

            _base6 = TabCreate<BotTabSimple>();
            _base6.CandleFinishedEvent += _base6_CandleFinishedEvent; 
            _futs6 = TabCreate<BotTabScreener>();
            _futs6.CandleFinishedEvent += _futs6_CandleFinishedEvent;
            CreateIndicators(_base6, _futs6);

            _base7 = TabCreate<BotTabSimple>();
            _base7.CandleFinishedEvent += _base7_CandleFinishedEvent; 
            _futs7 = TabCreate<BotTabScreener>();
            _futs7.CandleFinishedEvent += _futs7_CandleFinishedEvent;
            CreateIndicators(_base7, _futs7);

            _base8 = TabCreate<BotTabSimple>();
            _base8.CandleFinishedEvent += _base8_CandleFinishedEvent;
            _futs8 = TabCreate<BotTabScreener>();
            _futs8.CandleFinishedEvent += _futs8_CandleFinishedEvent;
            CreateIndicators(_base8, _futs8);

            _base9 = TabCreate<BotTabSimple>();
            _base9.CandleFinishedEvent += _base9_CandleFinishedEvent; 
            _futs9 = TabCreate<BotTabScreener>();
            _futs9.CandleFinishedEvent += _futs9_CandleFinishedEvent;
            CreateIndicators(_base9, _futs9);

            _base10 = TabCreate<BotTabSimple>();
            _base10.CandleFinishedEvent += _base10_CandleFinishedEvent; 
            _futs10 = TabCreate<BotTabScreener>();
            _futs10.CandleFinishedEvent += _futs10_CandleFinishedEvent;
            CreateIndicators(_base10, _futs10);

            BotTabScreener[] futuresScreeners = { _futs1, _futs2, _futs3, _futs4, _futs5, _futs6, _futs7, _futs8, _futs9, _futs10 };

            for (int i = 0; i < futuresScreeners.Length; i++)
            {
                futuresScreeners[i].PositionOpeningSuccesEvent += Futures_PositionOpeningSuccesEvent;
                futuresScreeners[i].PositionNetVolumeChangeEvent += Futures_PositionNetVolumeChangeEvent;
            }

            ParametrsChangeByUser += FuturesStartContangoScreener_ParametrsChangeByUser;

            // Subscribe to receive events/commands from Telegram
            ServerTelegram.GetServer().TelegramCommandEvent += TelegramCommandHandler;

            Description = OsLocalization.ConvertToLocString(
              "Eng:Trend futures screener on the Bollinger channel breakout. With a filter by the stage of the futures deviation from the base. Designed for the MOEX stock futures market_" +
              "Ru:Трендовый скринер фьючерсов на пробое канала Боллинджер. С фильтром по стадии отклонения фьючерса от базы. Рассчитана на рынок фьючерсов на акции MOEX_");
        }

        private string _lastRegime = BotTradeRegime.Off.ToString();
        private void TelegramCommandHandler(string botName, Command cmd)
        {
            if (botName != null && !NameStrategyUniq.Equals(botName))
                return;

            if (cmd == Command.StopAllBots || cmd == Command.StopBot)
            {
                _lastRegime = _regime;
                _regime.ValueString = BotTradeRegime.Off.ToString();

                SendNewLogMessage($"Changed Bot {NameStrategyUniq} Regime to {_regime.ValueString} " +
                                  $"by telegram command {cmd}", LogMessageType.User);
            }
            else if ((cmd == Command.StartAllBots || cmd == Command.StartBot) &&
                _regime.ValueString == BotTradeRegime.Off.ToString())
            {
                if (_lastRegime != BotTradeRegime.Off.ToString())
                    _regime.ValueString = _lastRegime;
                else
                    _regime.ValueString = BotTradeRegime.On.ToString();

                //changing bot mode to its previous state or On
                SendNewLogMessage($"Changed bot {NameStrategyUniq} mode to state {_regime.ValueString} " +
                                  $"by telegram command {cmd}", LogMessageType.User);
            }
            else if (cmd == Command.CancelAllActiveOrders)
            {
                //Some logic for cancel all active orders
            }
            else if (cmd == Command.GetStatus)
            {
                List<Journal.Journal> journals = GetJournals();

                int count = 0;
                decimal profit = 0;
                decimal inputs = 0;

                for (int j = 0; j < journals.Count; j++)
                {
                    Journal.Journal curJournal = journals[j];

                    for (int i2 = 0; i2 < curJournal.OpenPositions.Count; i2++)
                    {
                        Position position = curJournal.OpenPositions[i2];
                        count++;
                        profit += position.ProfitPortfolioAbs;
                        inputs += position.OpenVolume * position.EntryPrice * position.Lots;
                    }
                }

                SendNewLogMessage($"\nBot {NameStrategyUniq} is {_regime.ValueString}.\n" +
                                  $"Server Status - {SDKServerStatus.Get(this)}.\n" +
                                  $"Positions count {count}.\n" +
                                  $"Total invested {inputs.ToString("F2")}.\n" +
                                  $"Profit for all {profit.ToString("F2")}.\n"
                                  , LogMessageType.User);
            }
        }


        private void ButtonShowContango_UserClickOnButtonEvent()
        {
            try
            {
                string message = "";


                if(_contangoValues.Count > 0)
                {
                    for (int i = 0; i < _contangoValues.Count; i++)
                    {
                        message +=
                            _contangoValues[i].SecurityName
                            + " Time: " + _contangoValues[i].LastTimeUpdate
                            + " Value%: " + Math.Round(_contangoValues[i].ContangoPercent, 3)
                            + "\n";
                    }
                }
                else
                {
                    message = "No values contango";
                }

                SendNewLogMessage(message, Logging.LogMessageType.Error);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(),Logging.LogMessageType.Error);
            } 
            
        }

        private void FuturesStartContangoScreener_ParametrsChangeByUser()
        {
            UpdateSettingsInIndicators(_base1, _futs1);
            UpdateSettingsInIndicators(_base2, _futs2);
            UpdateSettingsInIndicators(_base3, _futs3);
            UpdateSettingsInIndicators(_base4, _futs4);
            UpdateSettingsInIndicators(_base5, _futs5);
            UpdateSettingsInIndicators(_base6, _futs6);
            UpdateSettingsInIndicators(_base7, _futs7);
            UpdateSettingsInIndicators(_base8, _futs8);
            UpdateSettingsInIndicators(_base9, _futs9);
            UpdateSettingsInIndicators(_base10, _futs10);
        }

        // Номера и типы индикаторов в скринере. Индикаторы ищутся по имени (номер + тип), а не по индексу:
        // скринер при синхронизации вкладок может пересоздать индикатор, и тот встанет в конец списка вкладки
        private const int BollingerNum = 1;
        private const string BollingerType = "Bollinger";
        private const int MaFilterNum = 2;
        private const string MaFilterType = "DEMA_ssma";

        private void CreateIndicators(BotTabSimple baseSource, BotTabScreener futuresSource)
        {
            futuresSource.CreateCandleIndicator(BollingerNum, BollingerType, new List<string>() {
                _bollingerLength.ValueInt.ToString(), _bollingerDeviation.ValueDecimal.ToString() }, "Prime");

            futuresSource.CreateCandleIndicator(MaFilterNum, MaFilterType, new List<string>() { _maFilterLength.ValueInt.ToString() }, "Prime");
        }

        private void UpdateSettingsInIndicators(BotTabSimple baseSource, BotTabScreener futuresSource)
        {
            SetScreenerIndicatorParameters(futuresSource, BollingerNum, new List<string>()
             {
                 _bollingerLength.ValueInt.ToString(),
                 _bollingerDeviation.ValueDecimal.ToString()
             });

            SetScreenerIndicatorParameters(futuresSource, MaFilterNum, new List<string>()
                {
                    _maFilterLength.ValueInt.ToString()
                });

            futuresSource.UpdateIndicatorsParameters();
        }

        private void SetScreenerIndicatorParameters(BotTabScreener screener, int num, List<string> parameters)
        {
            IndicatorOnTabs indicator = screener._indicators.Find(ind => ind.Num == num);

            if (indicator != null)
            {
                indicator.Parameters = parameters;
            }
        }

        // Индикатор вкладки скринера по номеру и типу (имя индикатора - номер + тип + имя скринера)
        private Aindicator FindIndicator(BotTabSimple tab, int num, string type)
        {
            if (tab.Indicators == null)
            {
                return null;
            }

            string prefix = num + type;

            for (int i = 0; i < tab.Indicators.Count; i++)
            {
                Aindicator ind = tab.Indicators[i] as Aindicator;

                if (ind != null
                    && ind.Name != null
                    && ind.Name.StartsWith(prefix))
                {
                    return ind;
                }
            }

            return null;
        }

        #region Logic Entry

        private void _futs1_CandleFinishedEvent(List<Candle> candles, BotTabSimple arg2)
        {
            TryEntryLogic(_base1, _futs1, candles);
        }

        private void _base1_CandleFinishedEvent(List<Candle> candles)
        {
            TryEntryLogic(_base1, _futs1, candles);
        }

        private void _futs2_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base2, _futs2, arg1);
        }

        private void _base2_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base2, _futs2, obj);
        }

        private void _futs3_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base3, _futs3, arg1);
        }

        private void _base3_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base3, _futs3, obj);
        }

        private void _futs4_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base4, _futs4, arg1);
        }

        private void _base4_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base4, _futs4, obj);
        }

        private void _futs5_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base5, _futs5, arg1);
        }

        private void _base5_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base5, _futs5, obj);
        }

        private void _futs6_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base6, _futs6, arg1);
        }

        private void _base6_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base6, _futs6, obj);
        }

        private void _futs7_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base7, _futs7, arg1);
        }

        private void _base7_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base7, _futs7, obj);
        }

        private void _futs8_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base8, _futs8, arg1);
        }

        private void _base8_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base8, _futs8, obj);
        }

        private void _futs9_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base9, _futs9, arg1);
        }

        private void _base9_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base9, _futs9, obj);
        }

        private void _futs10_CandleFinishedEvent(List<Candle> arg1, BotTabSimple arg2)
        {
            TryEntryLogic(_base10, _futs10, arg1);
        }

        private void _base10_CandleFinishedEvent(List<Candle> obj)
        {
            TryEntryLogic(_base10, _futs10, obj);
        }

        #endregion

        #region Logic

        // eventCandles - свечи источника, завершение свечи которого вызвало проверку
        private void TryEntryLogic(BotTabSimple baseSource, BotTabScreener futuresScreener, List<Candle> eventCandles)
        {
            if(_regime.ValueString == "Off")
            {
                return;
            }

            if(baseSource.IsConnected == false
                || baseSource.IsReadyToTrade == false)
            {
                return;
            }

            List<Candle> baseCandles = baseSource.CandlesFinishedOnly;

            if(baseCandles == null 
                || baseCandles.Count < 20)
            {
                return;
            }

            if (_tradePeriodsSettings.CanTradeThisTime(baseCandles[^1].TimeStart) == false)
            {
                return;
            }

            BotTabSimple futuresSource = GetFuturesToTrade(baseSource, futuresScreener, baseCandles[^1].TimeStart);

            if(futuresSource == null)
            {
                return;
            }

            if(futuresSource.IsConnected == false
                || futuresSource.IsReadyToTrade == false)
            {
                return;
            }

            List<Candle> futuresCandles = futuresSource.CandlesFinishedOnly;

            if (futuresCandles == null 
                || futuresCandles.Count < 20)
            {
                return;
            }

            if (futuresCandles[^1].TimeStart != baseCandles[^1].TimeStart)
            {
                return;
            }

            if (this.StartProgram == StartProgram.IsOsTrader
                && eventCandles[^1].TimeStart != baseCandles[^1].TimeStart)
            { // свечу завершил другой контракт скринера, а у пары она ещё идёт. Ждём пару, по прошлой свече не торгуем
                return;
            }

            if (_contangoFilterRegime.ValueString != "Off")
            {
                SetContangoValues(baseSource, futuresSource);
            }

            if (CanTradeThisSecurity(baseSource.Security.Name) == false)
            {
                return;
            }

            if(this.StartProgram == StartProgram.IsOsTrader)
            {
                DateTime candleTime = baseCandles[^1].TimeStart;

                if(GetLastEntryLogicTime(baseSource.Security.Name) == candleTime)
                { // если по этой паре в реале уже был вход в логику на этой свече
                    return;
                }
                SetLastLogicEntryTime(baseSource.Security.Name, candleTime);
            }

            List <Position> futuresPositions = futuresSource.PositionsOpenAll;

            if(futuresPositions.Count > 0)
            { // вход в логику закрытия позиции
                TryClosePositionLogic(baseSource, futuresSource, baseCandles, futuresCandles, futuresPositions[0]);
            }
            else
            { // вход в логику открытия позиций
                TryOpenPositionLogic(baseSource, futuresSource, baseCandles, futuresCandles);
            }
        }

        private BotTabSimple GetFuturesToTrade(BotTabSimple baseSource, BotTabScreener futures, DateTime currentTime)
        {
            /*
            Берём фьюч в пару:
            1) Если уже есть позиция
            2) Берём ближайшую пару фьюч / спот. 
            2.2) Если до ближайшего фьючерса меньше 5 дней до экспирации, не учитываем его как точку входа.
            2.3) Но не дальше чем 4 месяца, на случай если пропущена серия в тестере.
            */

            // 1 берём фьючерс, если по нему уже есть открытая позиция

            for (int i = 0;i < futures.Tabs.Count;i++)
            {
                BotTabSimple currentFutures = futures.Tabs[i];

                if(currentFutures.PositionsOpenAll.Count != 0)
                {
                    return currentFutures;
                }
            }

            // 2 теперь пробуем найти ближайший

            return GetNearestFutures(futures, currentTime);
        }

        private BotTabSimple GetNearestFutures(BotTabScreener futures, DateTime currentTime)
        {
            BotTabSimple selectedFutures = null;
            DateTime selectedExpiration = DateTime.MinValue;

            for (int i = 0;i < futures.Tabs.Count;i++)
            {
                Security sec = futures.Tabs[i].Security;

                if (sec == null)
                {
                    continue;
                }

                DateTime expiration = GetFuturesExpiration(sec);

                if (expiration == DateTime.MinValue)
                {
                    continue;
                }

                double daysByExpiration = (expiration - currentTime).TotalDays;

                if(daysByExpiration < (double)_closeAtExpirationDays.ValueDecimal
                    || daysByExpiration > 100)
                {
                    continue;
                }

                if (selectedFutures != null
                    && selectedExpiration < expiration)
                {
                    continue;
                }

                selectedFutures = futures.Tabs[i];
                selectedExpiration = expiration;
            }

            return selectedFutures;
        }

        // Кризисный период, в который тестер и оптимизатор не открывают позиции: февраль-март 2020 и 2022.
        // В реальной торговле параметр не создаётся
        private bool IsBlockedCrisisPeriod(DateTime time)
        {
            if (_noEntriesInCrisis == null
                || _noEntriesInCrisis.ValueBool == false)
            {
                return false;
            }

            return (time.Year == 2020 || time.Year == 2022)
                && (time.Month == 2 || time.Month == 3);
        }

        private void TryOpenPositionLogic(
            BotTabSimple baseSource,
            BotTabSimple futuresSource,
            List<Candle> baseCandles,
            List<Candle> futuresCandles)
        {
            if (IsBlockedCrisisPeriod(futuresCandles[^1].TimeStart))
            {
                return;
            }

            // 1 берём по обоим вкладкам боллинджеры

            Aindicator futuresBollinger = FindIndicator(futuresSource, BollingerNum, BollingerType);
            Aindicator ma = FindIndicator(futuresSource, MaFilterNum, MaFilterType);

            if (futuresBollinger == null
                || ma == null
                || ma.DataSeries[0].Values.Count < 11)
            {
                return;
            }

            if (futuresBollinger.DataSeries[0].Last == 0)
            {
                return;
            }

            // 2 проверяем условия 

            decimal maLast = ma.DataSeries[0].Last;
            decimal maPrev = ma.DataSeries[0].Values[^11];

            decimal futuresLastPrice = futuresCandles[^1].Close;

            if(this.StartProgram == StartProgram.IsOsTrader)
            { // если у нас реальные торги, берём цену из стакана
                futuresLastPrice = futuresSource.PriceCenterMarketDepth;

                if(futuresLastPrice == 0)
                {
                    return;
                }
            }

            if(_regime.ValueString != "OnlyShort"
                && futuresLastPrice > futuresBollinger.DataSeries[0].Last   // фьючерс выше верхнего боллинджера
                && maLast > maPrev * (1m + _maThressholdValue.ValueDecimal * 0.01m))
            {// Лонг

                if(_contangoFilterRegime.ValueString != "Off")
                {
                    int stageContango = GetContangoStage(futuresSource.Security.Name);

                    if (stageContango != _contangoStageToTradeLong.ValueInt)
                    {
                        return;
                    }
                }

                OpenPosition(futuresSource, Side.Buy, futuresCandles[^1].TimeStart);
                
                
            }
            else if (_regime.ValueString != "OnlyLong"
                && futuresLastPrice < futuresBollinger.DataSeries[1].Last // фьючерс ниже нижнего боллинджера
                && maLast < maPrev * (1m - _maThressholdValue.ValueDecimal * 0.01m))
            {// Шорт

                if (_contangoFilterRegime.ValueString != "Off")
                {
                    int stageContango = GetContangoStage(futuresSource.Security.Name);

                    if (stageContango != _contangoStageToTradeShort.ValueInt)
                    {
                        return;
                    } 
                }

                OpenPosition(futuresSource, Side.Sell, futuresCandles[^1].TimeStart);
            }

        }

        // Вход с учётом фильтра флета. Без фильтра - обычный объём
        private void OpenPosition(BotTabSimple futuresSource, Side side, DateTime currentTime)
        {
            decimal volumeMultiplier = GetFlatVolumeMultiplier(futuresSource, currentTime, out string signal);

            if (volumeMultiplier <= 0)
            {
                return;
            }

            decimal volume = GetVolume(futuresSource, volumeMultiplier);

            if (volumeMultiplier != 1
                && volume <= 0)
            {// уменьшенный объём округлился до нуля контрактов
                return;
            }

            if (side == Side.Buy)
            {
                futuresSource.BuyAtIcebergMarket(volume, _icebergCount.ValueInt, 1000, signal);
            }
            else
            {
                futuresSource.SellAtIcebergMarket(volume, _icebergCount.ValueInt, 1000, signal);
            }
        }

        private void TryClosePositionLogic(
            BotTabSimple baseSource,
            BotTabSimple futuresSource,
            List<Candle> baseCandles,
            List<Candle> futuresCandles,
            Position pos)
        {

            /*
            Выход:
                   1) Фьючерс закрылся с обратной стороны боллинджера. Подключаемый
                   2) Выходим из позиции по фьючу, если до экспирации меньше или равно 2 торговых дня. По любой цене. 
            */

            // после частичной фиксации позиция осталась в Closing без стопа - возвращаем Open и стоп
            RestoreAfterPartialClose(futuresSource, pos);

            if (StartProgram != StartProgram.IsOsTrader)
            {
                if (pos.State != PositionStateType.Open)
                {// в тестере и оптимизаторе не допускаем спама ордерами
                    return;
                }
            }

            Aindicator futuresBollinger = FindIndicator(futuresSource, BollingerNum, BollingerType);

            if (futuresBollinger == null)
            {
                return;
            }

            if (futuresBollinger.DataSeries[0].Last == 0)
            {
                return;
            }

            decimal baseLastPrice = baseCandles[^1].Close;
            decimal futuresLastPrice = futuresCandles[^1].Close;

            bool needToExit = false;

            decimal closeLevel = GetCloseLevel(futuresBollinger, pos.Direction);

            if (pos.Direction == Side.Buy && futuresLastPrice < closeLevel)
            {
                needToExit = true;
            }

            if (pos.Direction == Side.Sell && futuresLastPrice > closeLevel)
            {
                needToExit = true;
            }

            double daysByExpiration = (GetFuturesExpiration(futuresSource.Security) - futuresCandles[^1].TimeStart).TotalDays;

            if (daysByExpiration < (double)_closeAtExpirationDays.ValueDecimal)
            {
                needToExit = true;
            }

            if (needToExit == true)
            {
                futuresSource.CloseAtIcebergMarket(pos, pos.OpenVolume, _icebergCount.ValueInt, 1000);
                return;
            }

            if (TryTakePartialProfit(futuresSource, pos, futuresLastPrice))
            {
                return;
            }

            TrySetStopByReverseLine(futuresSource, pos, closeLevel);
        }

        // Частичная фиксация, когда свеча закрылась с прибылью от цены входа не меньше уровня стороны.
        // Once - один раз за позицию, уровень "... take profit %".
        // Ladder - уровень ступени n (с 0) = "... take profit %" + n * "... take profit step %"; n - число уже
        // отправленных ступеней. За свечу закрывается не больше одной ступени.
        // true - ордер отправлен, стоп на этой свече не трогаем
        private bool TryTakePartialProfit(BotTabSimple futuresSource, Position pos, decimal lastClose)
        {
            bool isLong = pos.Direction == Side.Buy;

            string mode = isLong ? _longTakeProfitMode.ValueString : _shortTakeProfitMode.ValueString;
            decimal takeProfit = isLong ? _longTakeProfitPercent.ValueDecimal : _shortTakeProfitPercent.ValueDecimal;

            if (mode == "Off"
                || takeProfit <= 0
                || pos.EntryPrice <= 0
                || lastClose <= 0
                || pos.OpenActive
                || pos.CloseActive)
            {
                return false;
            }

            decimal openVolume = pos.OpenVolume;

            if (openVolume <= 0)
            {
                return false;
            }

            int steps = GetPartialClosesCount(pos);

            decimal level = takeProfit;

            if (mode == "Ladder")
            {
                decimal step = isLong ? _longTakeProfitStep.ValueDecimal : _shortTakeProfitStep.ValueDecimal;

                if (step <= 0)
                {
                    return false;
                }

                level = takeProfit + steps * step;
            }
            else if (steps > 0)
            {
                // Once: фиксация уже была
                return false;
            }

            decimal profitPercent = isLong
                ? (lastClose / pos.EntryPrice - 1m) * 100m
                : (1m - lastClose / pos.EntryPrice) * 100m;

            if (profitPercent < level)
            {
                return false;
            }

            decimal part = isLong ? _longTakeProfitPart.ValueDecimal : _shortTakeProfitPart.ValueDecimal;

            decimal closeVolume = part >= 100m ? openVolume : RoundVolume(futuresSource, openVolume * part / 100m);

            if (closeVolume <= 0)
            {
                return false;
            }

            if (closeVolume > openVolume)
            {
                closeVolume = openVolume;
            }

            SetPartialClosesCount(pos, steps + 1);

            futuresSource.CloseAtIcebergMarket(pos, closeVolume, _icebergCount.ValueInt, 1000, "PartialTakeProfit");

            return true;
        }

        // Число ступеней частичной фиксации, хранится в комментарии позиции ("TpSteps=N"):
        // в реале ступень может исполниться несколькими ордерами айсберга, поэтому по ордерам не считается
        private const string TpStepsPrefix = "TpSteps=";

        private int GetPartialClosesCount(Position pos)
        {
            string comment = pos.Comment;

            if (string.IsNullOrEmpty(comment) == false
                && comment.StartsWith(TpStepsPrefix)
                && int.TryParse(comment.Substring(TpStepsPrefix.Length), out int steps))
            {
                return steps;
            }

            return 0;
        }

        private void SetPartialClosesCount(Position pos, int count)
        {
            pos.Comment = TpStepsPrefix + count;
        }

        // Округление объёма вниз: в реале до точности бумаги, в тестере и оптимизаторе - 7 знаков (как в GetVolume)
        private decimal RoundVolume(BotTabSimple tab, decimal volume)
        {
            if (StartProgram == StartProgram.IsOsTrader)
            {
                if (tab.Security.DecimalsVolume <= 0)
                {
                    return Math.Floor(volume);
                }

                return Math.Round(volume, tab.Security.DecimalsVolume, MidpointRounding.ToNegativeInfinity);
            }

            return Math.Round(volume, 7, MidpointRounding.ToNegativeInfinity);
        }

        private void Futures_PositionNetVolumeChangeEvent(Position pos, BotTabSimple futuresSource)
        {
            try
            {
                RestoreAfterPartialClose(futuresSource, pos);
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        // После частичного закрытия OsEngine оставляет позицию в состоянии Closing и снимает стоп.
        // Возвращаем Open (если активных ордеров нет) и выставляем стоп заново на прежнем уровне.
        // Только для позиций, где была частичная фиксация: остальные позиции сопровождаются как раньше
        private void RestoreAfterPartialClose(BotTabSimple futuresSource, Position pos)
        {
            if (pos == null
                || pos.OpenVolume <= 0
                || pos.OpenActive
                || pos.CloseActive
                || GetPartialClosesCount(pos) == 0)
            {
                return;
            }

            if (pos.State == PositionStateType.Closing)
            {
                pos.State = PositionStateType.Open;
            }

            if (pos.State != PositionStateType.Open
                || pos.StopOrderIsActive
                || pos.StopOrderRedLine <= 0
                || (_stopByReverseLine.ValueBool == false
                    && _trailingStop.ValueBool == false))
            {
                return;
            }

            string signal = string.IsNullOrEmpty(pos.SignalTypeStop) ? "StopByReverseLine" : pos.SignalTypeStop;

            futuresSource.CloseAtStopMarket(pos, pos.StopOrderRedLine, signal);
        }

        // Уровень выхода: от центра канала к обратной линии с коэффициентом K. K = 1 - сама обратная линия
        private decimal GetCloseLevel(Aindicator bollinger, Side direction)
        {
            int indexLine = direction == Side.Buy ? 1 : 0;

            return bollinger.DataSeries[2].Last +
                _closeByReverseLineK.ValueDecimal * (bollinger.DataSeries[indexLine].Last - bollinger.DataSeries[2].Last);
        }

        private void Futures_PositionOpeningSuccesEvent(Position pos, BotTabSimple futuresSource)
        {
            try
            {
                if (_stopByReverseLine.ValueBool == false
                    && _trailingStop.ValueBool == false)
                {
                    return;
                }

                Aindicator futuresBollinger = FindIndicator(futuresSource, BollingerNum, BollingerType);

                if (futuresBollinger == null
                    || futuresBollinger.DataSeries[0].Last == 0)
                {
                    return;
                }

                TrySetStopByReverseLine(futuresSource, pos, GetCloseLevel(futuresBollinger, pos.Direction));
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void TrySetStopByReverseLine(BotTabSimple futuresSource, Position pos, decimal stopLevel)
        {
            if (_stopByReverseLine.ValueBool == false
                && _trailingStop.ValueBool == false)
            {
                return;
            }

            if (pos.State != PositionStateType.Open
                || stopLevel <= 0)
            {// пока позиция закрывается, стоп не трогаем, чтобы не закрыть её второй раз
                return;
            }

            // 1 стоп по обратной стороне канала. Ставится один раз, дальше двигает только трейлинг

            if (_stopByReverseLine.ValueBool == true
                && pos.StopOrderIsActive == false)
            {
                futuresSource.CloseAtStopMarket(pos, stopLevel, "StopByReverseLine");
                return;
            }

            // 2 трейлинг. Стоп двигается только в сторону позиции

            if (_trailingStop.ValueBool == false)
            {
                return;
            }

            if (_trailingStopInLoss.ValueBool == false)
            {// без разрешения на убыточную зону трейлинг начинается, когда уровень выхода дошёл до цены входа
                if (pos.Direction == Side.Buy && stopLevel < pos.EntryPrice)
                {
                    return;
                }

                if (pos.Direction == Side.Sell && stopLevel > pos.EntryPrice)
                {
                    return;
                }
            }

            futuresSource.CloseAtTrailingStopMarket(pos, stopLevel, "TrailingStopByReverseLine");
        }

        #endregion

        #region Helpers

        // Method for calculating the volume of entry into a position
        // volumeMultiplier - множитель фильтра флета, 1 - обычный объём
        private decimal GetVolume(BotTabSimple tab, decimal volumeMultiplier)
        {
            decimal volume = 0;
            decimal volumeSetting = _volume.ValueDecimal * volumeMultiplier;

            if (_volumeType.ValueString == "Contracts")
            {
                volume = volumeSetting;

                if (volumeMultiplier != 1)
                {
                    volume = RoundVolume(tab, volume);
                }
            }
            else if (_volumeType.ValueString == "Contract currency")
            {
                decimal contractPrice = tab.PriceBestAsk;
                volume = volumeSetting / contractPrice;

                if (StartProgram == StartProgram.IsOsTrader)
                {
                    IServerPermission serverPermission = ServerMaster.GetServerPermission(tab.Connector.ServerType);

                    if (serverPermission != null &&
                        serverPermission.IsUseLotToCalculateProfit &&
                    tab.Security.Lot != 0 &&
                        tab.Security.Lot > 1)
                    {
                        volume = volumeSetting / (contractPrice * tab.Security.Lot);
                    }

                    volume = Math.Round(volume, tab.Security.DecimalsVolume);
                }
                else // Tester or Optimizer
                {
                    volume = Math.Round(volume, 6);
                }
            }
            else if (_volumeType.ValueString == "Deposit percent")
            {
                Portfolio myPortfolio = tab.Portfolio;

                if (myPortfolio == null)
                {
                    return 0;
                }

                decimal portfolioPrimeAsset = 0;

                if (_tradeAssetInPortfolio.ValueString == "Prime")
                {
                    portfolioPrimeAsset = myPortfolio.ValueCurrent;
                }
                else
                {
                    List<PositionOnBoard> positionOnBoard = myPortfolio.GetPositionOnBoard();

                    if (positionOnBoard == null)
                    {
                        return 0;
                    }

                    for (int i = 0; i < positionOnBoard.Count; i++)
                    {
                        if (positionOnBoard[i].SecurityNameCode == _tradeAssetInPortfolio.ValueString)
                        {
                            portfolioPrimeAsset = positionOnBoard[i].ValueCurrent;
                            break;
                        }
                    }
                }

                if (portfolioPrimeAsset == 0)
                {
                    SendNewLogMessage("Can`t found portfolio " + _tradeAssetInPortfolio.ValueString, Logging.LogMessageType.Error);
                    return 0;
                }

                decimal moneyOnPosition = portfolioPrimeAsset * (volumeSetting / 100);

                decimal qty = moneyOnPosition / tab.PriceBestAsk / tab.Security.Lot;

                if (tab.StartProgram == StartProgram.IsOsTrader)
                {
                    if (tab.Security.UsePriceStepCostToCalculateVolume == true
                       && tab.Security.PriceStep != tab.Security.PriceStepCost
                       && tab.PriceBestAsk != 0
                       && tab.Security.PriceStep != 0
                       && tab.Security.PriceStepCost != 0)
                    {// расчёт количества контрактов для фьючерсов и опционов на Мосбирже
                        qty = moneyOnPosition / (tab.PriceBestAsk / tab.Security.PriceStep * tab.Security.PriceStepCost);
                    }
                    qty = Math.Round(qty, tab.Security.DecimalsVolume);
                }
                else
                {
                    qty = Math.Round(qty, 7);
                }

                return qty;
            }

            return volume;
        }

        // Время начала последней свечи, по которой пара уже заходила в логику
        private List<LastTradeTimeValue> _entryLogicByBaseSecurityInReal = new List<LastTradeTimeValue>();

        private void SetLastLogicEntryTime(string securityBase, DateTime time)
        {
            for (int i = 0; i < _entryLogicByBaseSecurityInReal.Count; i++)
            {
                if (_entryLogicByBaseSecurityInReal[i].SecurityName == securityBase)
                {
                    _entryLogicByBaseSecurityInReal[i].Time = time;
                    return;
                }
            }

            LastTradeTimeValue newValue = new LastTradeTimeValue();
            newValue.SecurityName = securityBase;
            newValue.Time = time;
            _entryLogicByBaseSecurityInReal.Add(newValue);
        }

        private DateTime GetLastEntryLogicTime(string securityBase)
        {
            for(int i = 0;i < _entryLogicByBaseSecurityInReal.Count;i++)
            {
                if (_entryLogicByBaseSecurityInReal[i].SecurityName == securityBase)
                {
                    return _entryLogicByBaseSecurityInReal[i].Time;
                }
            }

            return DateTime.MinValue;
        }

        #endregion

        #region Flat filter

        // Данные старше стольких дней для ER не используются
        private const int ErMaxAgeDays = 5;

        // Множитель объёма нового входа: 1 - обычный объём, 0 - вход запрещён.
        // signal - значение ER для сигнала открытия позиции, null - фильтр выключен или ER посчитать нельзя
        private decimal GetFlatVolumeMultiplier(BotTabSimple futuresSource, DateTime currentTime, out string signal)
        {
            signal = null;

            if (_flatFilterRegime.ValueString == "Off")
            {
                return 1;
            }

            decimal er = _erSource.ValueString == "Security"
                ? GetSecurityEfficiencyRatio(futuresSource, currentTime)
                : GetMarketEfficiencyRatio(currentTime);

            if (er < 0)
            {// посчитать нельзя - торгуем обычным объёмом
                return 1;
            }

            signal = "ER=" + Math.Round(er, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);

            if (er >= _erThreshold.ValueDecimal)
            {
                return 1;
            }

            if (_flatFilterRegime.ValueString == "BlockEntry")
            {
                return 0;
            }

            return _flatVolumeMultiplier.ValueDecimal;
        }

        // Среднее ER ближайших фьючерсов по инструментам с включённой торговлей. -1 - посчитать нельзя
        private decimal GetMarketEfficiencyRatio(DateTime currentTime)
        {
            BotTabScreener[] futures = { _futs1, _futs2, _futs3, _futs4, _futs5, _futs6, _futs7, _futs8, _futs9, _futs10 };

            StrategyParameterBool[] tradeRegimes = { _tradeRegimeSecurity1, _tradeRegimeSecurity2, _tradeRegimeSecurity3,
                _tradeRegimeSecurity4, _tradeRegimeSecurity5, _tradeRegimeSecurity6, _tradeRegimeSecurity7,
                _tradeRegimeSecurity8, _tradeRegimeSecurity9, _tradeRegimeSecurity10 };

            int securitiesCount = 0;
            int valuesCount = 0;
            decimal sum = 0;

            for (int i = 0; i < futures.Length; i++)
            {
                if (tradeRegimes[i].ValueBool == false)
                {
                    continue;
                }

                securitiesCount++;

                // контракт выбираем на начало дня, чтобы он не сменился внутри дня
                BotTabSimple source = GetNearestFutures(futures[i], currentTime.Date);

                if (source == null)
                {
                    continue;
                }

                decimal er = GetSecurityEfficiencyRatio(source, currentTime);

                if (er < 0)
                {
                    continue;
                }

                sum += er;
                valuesCount++;
            }

            if (valuesCount == 0
                || valuesCount * 2 < securitiesCount)
            {
                return -1;
            }

            return sum / valuesCount;
        }

        private decimal GetSecurityEfficiencyRatio(BotTabSimple source, DateTime currentTime)
        {
            return GetEfficiencyRatio(source.CandlesFinishedOnly, currentTime,
                _erLength.ValueInt, _erUpdateRegime.ValueString == "OncePerDay");
        }

        // ER = |Close - Close length свечей назад| / сумма |изменений Close| за те же length свечей.
        // Встроенный индикатор EfficiencyRatio берёт в знаменатель на одно изменение больше, поэтому считаем сами.
        // -1 - посчитать нельзя
        private static decimal GetEfficiencyRatio(List<Candle> candles, DateTime currentTime, int length, bool oncePerDay)
        {
            int last = GetLastCandleIndexForEr(candles, currentTime, oncePerDay);

            if (length < 1
                || last < length)
            {
                return -1;
            }

            decimal path = 0;

            for (int i = last - length + 1; i <= last; i++)
            {
                path += Math.Abs(candles[i].Close - candles[i - 1].Close);
            }

            if (path == 0)
            {
                return -1;
            }

            return Math.Abs(candles[last].Close - candles[last - length].Close) / path;
        }

        // Свеча, на которой заканчивается расчёт ER. -1 - свежих данных нет
        // oncePerDay - последняя свеча основной сессии буднего дня до текущего дня, иначе - последняя перед текущей
        private static int GetLastCandleIndexForEr(List<Candle> candles, DateTime currentTime, bool oncePerDay)
        {
            if (candles == null)
            {
                return -1;
            }

            TimeSpan sessionStart = new TimeSpan(10, 0, 0);
            TimeSpan sessionEnd = new TimeSpan(18, 30, 0);

            for (int i = candles.Count - 1; i >= 0; i--)
            {
                DateTime time = candles[i].TimeStart;

                if ((currentTime.Date - time.Date).TotalDays > ErMaxAgeDays)
                {
                    return -1;
                }

                if (oncePerDay == false)
                {
                    if (time < currentTime)
                    {
                        return i;
                    }

                    continue;
                }

                if (time.Date < currentTime.Date
                    && time.DayOfWeek != DayOfWeek.Saturday
                    && time.DayOfWeek != DayOfWeek.Sunday
                    && time.TimeOfDay >= sessionStart
                    && time.TimeOfDay <= sessionEnd)
                {
                    return i;
                }
            }

            return -1;
        }

        #endregion

        #region Contango values

        private List<ContangoValue> _contangoValues = new List<ContangoValue>();

        private void SetContangoValues(BotTabSimple baseSource, BotTabSimple futuresSource)
        {
            if(baseSource.PriceBestAsk == 0)
            {
                return;
            }

            ContangoValue value = null;

            for(int i = 0;i < _contangoValues.Count;i++)
            {
                if (_contangoValues[i].SecurityName == futuresSource.Connector.SecurityName)
                {
                    value = _contangoValues[i];
                    value.LastTimeUpdate = futuresSource.TimeServerCurrent;
                    break;  
                }
            }

            for (int i = 0; i < _contangoValues.Count; i++)
            {
                if (_contangoValues[i].LastTimeUpdate > futuresSource.TimeServerCurrent)
                {
                    _contangoValues.RemoveAt(i);
                    i--;
                    continue;
                }
                if (_contangoValues[i].LastTimeUpdate.AddHours(2) < futuresSource.TimeServerCurrent)
                {
                    _contangoValues.RemoveAt(i);
                    i--;
                    continue;
                }
            }

            if (value == null)
            {
                value = new ContangoValue();
                value.SecurityName = futuresSource.Connector.SecurityName;

                _contangoValues.Add(value);
            }

            decimal coeff = 1;

            if(_contangoFilterRegime.ValueString == "On_MOEXStocksAuto")
            {
                coeff = GetAutoCoeff(baseSource.Security, baseSource.TimeServerCurrent);
            }
            else if (_contangoFilterRegime.ValueString == "On_Manual") 
            {
                if(this.TabsSimple[0].Security != null
                    && this.TabsSimple[0].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient1.ValueDecimal;
                }
                if (this.TabsSimple[1].Security != null
                    && this.TabsSimple[1].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient2.ValueDecimal;
                }
                if (this.TabsSimple[2].Security != null
                    && this.TabsSimple[2].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient3.ValueDecimal;
                }
                if (this.TabsSimple[3].Security != null
                    && this.TabsSimple[3].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient4.ValueDecimal;
                }
                if (this.TabsSimple[4].Security != null
                    && this.TabsSimple[4].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient5.ValueDecimal;
                }
                if (this.TabsSimple[5].Security != null
                   && this.TabsSimple[5].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient6.ValueDecimal;
                }
                if (this.TabsSimple[6].Security != null
                   && this.TabsSimple[6].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient7.ValueDecimal;
                }
                if (this.TabsSimple[7].Security != null
                    && this.TabsSimple[7].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient8.ValueDecimal;
                }
                if (this.TabsSimple[8].Security != null
                    && this.TabsSimple[8].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient9.ValueDecimal;
                }
                if (this.TabsSimple[9].Security != null
                    && this.TabsSimple[9].Security.Name == baseSource.Security.Name)
                {
                    coeff = _contangoCoefficient10.ValueDecimal;
                }
            }

            decimal contangoAbs = (futuresSource.PriceBestBid / coeff) - baseSource.PriceBestAsk;
            decimal contangoPercent = contangoAbs / (baseSource.PriceBestAsk / 100);

            value.ContangoPercent = contangoPercent;
            value.LastTimeUpdate = futuresSource.TimeServerCurrent;

            _contangoValues = _contangoValues.OrderBy(x => x.ContangoPercent).ToList();
        }

        private int GetContangoStage(string secName)
        {
            for (int i = 0; i < _contangoValues.Count; i++)
            {
                if (_contangoValues[i].SecurityName == secName)
                {
                    if(i <= _contangoFilterCountSecurities.ValueInt)
                    {
                        return 1;
                    }
                    else if (i >= _contangoValues.Count - _contangoFilterCountSecurities.ValueInt)
                    {
                        return 2;
                    }
                    else
                    {
                        return 0;
                    }
                }
            }

            return 0;
        }

        #endregion

        #region Auto-set securities to T-Investment / Transaq / FinamGrpc

        private void ButtonAutoDeploy_UserClickOnButtonEvent()
        {
            SetTSecurities();
        }

        public void SetTSecurities()
        {
            // коннектор для развёртывания: Т-Инвестиции, Transaq или FinamGrpc

            ServerType serverType = ServerType.TInvest;
            string connectorNameEng = "T-Invest";
            string connectorNameRu = "Т-Инвестиции";

            // у Transaq тип бумаги определяем по классу (борду): акции TQBR, фьючерсы FUT
            Predicate<Security> isStock = s => s.SecurityType == SecurityType.Stock;
            Predicate<Security> isFutures = s => s.SecurityType == SecurityType.Futures;

            if (_deployConnector.ValueString == "Transaq")
            {
                serverType = ServerType.Transaq;
                connectorNameEng = "Transaq";
                connectorNameRu = "Transaq";
                isStock = s => s.NameClass == "TQBR";
                isFutures = s => s.NameClass == "FUT";
            }
            else if (_deployConnector.ValueString == "FinamGrpc")
            {
                // у FinamGrpc тоже по классу: тип Futures есть и у календарных спредов, а акции бывают с других площадок
                serverType = ServerType.FinamGrpc;
                connectorNameEng = "FinamGrpc";
                connectorNameRu = "FinamGrpc";
                isStock = s => s.NameClass == "Stock MOEX";
                isFutures = s => s.NameClass == "Futures RTSX";
            }

            AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.ConvertToLocString(
                "Eng:Auto deploy will set the standard securities. 10 pairs of MOEX stock and futures via the " + connectorNameEng + " connector will be assigned to the sources. Current sources settings will be overwritten. Continue_" +
                "Ru:Авто-развёртывание установит стандартные бумаги. В источники будут прописаны 10 пар акция плюс фьючерсы MOEX через коннектор " + connectorNameRu + ". Текущие настройки источников будут перезаписаны. Продолжить_"));

            ui.ShowDialog();

            if (ui.UserAcceptAction == false)
            {
                return;
            }

            // 1 сервер выбранного коннектора должен быть включен

            List<AServer> servers = ServerMaster.GetAServers();

            if(servers == null
                || servers.Count == 0)
            {
                SendNewLogMessage("Сначала подключите коннектор " + connectorNameRu, Logging.LogMessageType.Error);
                return;
            }

            if(servers.Find(s => s.ServerType == serverType) == null)
            {
                SendNewLogMessage("Сначала подключите коннектор " + connectorNameRu, Logging.LogMessageType.Error);
                return;
            }

            // 2 номер портфеля должен быть указан

            string portfolioName = _portfolioNum.ValueString;

            if(string.IsNullOrEmpty(portfolioName) == true)
            {
                CustomMessageBoxUi uiInfo = new CustomMessageBoxUi(OsLocalization.ConvertToLocString(
                    "Eng:First set the portfolio number in the Auto deploy tab_" +
                    "Ru:Сначала укажите номер портфеля на вкладке Auto deploy_"));
                uiInfo.ShowDialog();

                SendNewLogMessage("Не указан портфель для развёртывания источников", Logging.LogMessageType.Error);
                return;
            }

            Portfolio myPortfolio = null;
            AServer myServer = null;

            for(int i = 0;i < servers.Count;i++)
            {
                if (servers[i].ServerType != serverType)
                {
                    continue;
                }

                List<Portfolio> portfoliosInServer = servers[i].Portfolios;

                if(portfoliosInServer == null
                    || portfoliosInServer.Count == 0)
                {
                    continue;
                }

                for(int j = 0;j < portfoliosInServer.Count;j++)
                {
                    if (portfoliosInServer[j].Number == portfolioName)
                    {
                        myServer = servers[i];
                        myPortfolio = portfoliosInServer[j];
                        break;
                    }
                }

                if(myServer != null)
                {
                    break;
                }
            }

            if(myServer == null)
            {
                CustomMessageBoxUi uiInfo = new CustomMessageBoxUi(OsLocalization.ConvertToLocString(
                    "Eng:Portfolio not found. Check the portfolio number and the " + connectorNameEng + " connector_" +
                    "Ru:Портфель не найден. Проверьте номер портфеля и коннектор " + connectorNameRu + "_"));
                uiInfo.ShowDialog();

                SendNewLogMessage("Не найден портфель и сервер. Возможно указан не верный портфель", Logging.LogMessageType.Error);
                return;
            }

            // 3 фьючерсная площадка и спот, должны быть подключены к коннектору

            List<Security> securitiesAll = myServer.Securities;

            if(securitiesAll == null 
                || securitiesAll.Count == 0)
            {
                SendNewLogMessage("В коннекторе не найдены бумаги. Возможно он не подключен", Logging.LogMessageType.Error);
                return;
            }

            if(securitiesAll.Find(s => isFutures(s)) == null)
            {
                SendNewLogMessage("В коннекторе не найдены фьючерсы. Возможно в коннекторе выключено разрешение на их скачивание. Это настраивается в коннекторе", Logging.LogMessageType.Error);
                return;
            }

            if (securitiesAll.Find(s => isStock(s)) == null)
            {
                SendNewLogMessage("В коннекторе не найдены акции. Возможно в коннекторе выключено разрешение на их скачивание. Это настраивается в коннекторе", Logging.LogMessageType.Error);
                return;
            }

            // 4 устанавливаем инструменты

            Security spotSber = securitiesAll.Find(s => s.Name == "SBER" && isStock(s));
            List<Security> futuresSber = 
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("SRH") || s.Name.StartsWith("SRM")
                || s.Name.StartsWith("SRZ") || s.Name.StartsWith("SRU")));

            SetSecurities(_base1, _futs1, spotSber, futuresSber, myPortfolio, myServer);

            Security spotSberPref = securitiesAll.Find(s => s.Name == "SBERP" && isStock(s));
            List<Security> futuresSberPref =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("SPH") || s.Name.StartsWith("SPM")
                || s.Name.StartsWith("SPZ") || s.Name.StartsWith("SPU")));

            SetSecurities(_base2, _futs2, spotSberPref, futuresSberPref, myPortfolio, myServer);

            Security spotGazp = securitiesAll.Find(s => s.Name == "GAZP" && isStock(s));
            List<Security> futuresGazp =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("GZH") || s.Name.StartsWith("GZM")
                || s.Name.StartsWith("GZZ") || s.Name.StartsWith("GZU")));

            SetSecurities(_base3, _futs3, spotGazp, futuresGazp, myPortfolio, myServer);

            Security spotRosn = securitiesAll.Find(s => s.Name == "ROSN" && isStock(s));
            List<Security> futuresRosn =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("RNH") || s.Name.StartsWith("RNM")
                || s.Name.StartsWith("RNZ") || s.Name.StartsWith("RNU")));

            SetSecurities(_base4, _futs4, spotRosn, futuresRosn, myPortfolio, myServer);

            Security spotLkoh = securitiesAll.Find(s => s.Name == "LKOH" && isStock(s));
            List<Security> futuresLkoh =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("LKH") || s.Name.StartsWith("LKM")
                || s.Name.StartsWith("LKZ") || s.Name.StartsWith("LKU")));

            SetSecurities(_base5, _futs5, spotLkoh, futuresLkoh, myPortfolio, myServer);

            Security spotVtb = securitiesAll.Find(s => s.Name == "VTBR" && isStock(s));
            List<Security> futuresVtb =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("VBH") || s.Name.StartsWith("VBM")
                || s.Name.StartsWith("VBZ") || s.Name.StartsWith("VBU")));

            SetSecurities(_base6, _futs6, spotVtb, futuresVtb, myPortfolio, myServer);

            Security spotNvtk = securitiesAll.Find(s => s.Name == "NVTK" && isStock(s));
            List<Security> futuresNvtk =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("NVH") || s.Name.StartsWith("NVM")
                || s.Name.StartsWith("NVZ") || s.Name.StartsWith("NVU")));

            SetSecurities(_base7, _futs7, spotNvtk, futuresNvtk, myPortfolio, myServer);

            Security spotAlrs = securitiesAll.Find(s => s.Name == "ALRS" && isStock(s));
            List<Security> futuresAlrs =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("ALH") || s.Name.StartsWith("ALM")
                || s.Name.StartsWith("ALZ") || s.Name.StartsWith("ALU")));

            SetSecurities(_base8, _futs8, spotAlrs, futuresAlrs, myPortfolio, myServer);

            Security spotAflt = securitiesAll.Find(s => s.Name == "AFLT" && isStock(s));
            List<Security> futuresAflt =
                securitiesAll.FindAll(s => isFutures(s) &&
               (s.Name.StartsWith("AFH") || s.Name.StartsWith("AFM")
                || s.Name.StartsWith("AFZ") || s.Name.StartsWith("AFU")));

            SetSecurities(_base9, _futs9, spotAflt, futuresAflt, myPortfolio, myServer);

            Security spotMgnt = securitiesAll.Find(s => s.Name == "MGNT" && isStock(s));
            List<Security> futuresMgnt =
                securitiesAll.FindAll(s => isFutures(s) &&
                (s.Name.StartsWith("MNH") || s.Name.StartsWith("MNM")
                || s.Name.StartsWith("MNZ") || s.Name.StartsWith("MNU")));

            SetSecurities(_base10, _futs10, spotMgnt, futuresMgnt, myPortfolio, myServer);
        }

        private void SetSecurities(BotTabSimple tabSpot, BotTabScreener tabFutures, 
            Security spotSecurity, List<Security> futuresSecurity, Portfolio portfolio, AServer server)
        {
            if(spotSecurity == null
                || futuresSecurity == null
                || futuresSecurity.Count == 0)
            {
                SendNewLogMessage("Не найдены акция или фьючерсы для источника " + tabSpot.TabName + ". Источник не изменён", Logging.LogMessageType.Error);
                return;
            }

            // У коннекторов разные классы бумаг. Вкладку контракта со старым классом скринер удалит и создаст заново
            // вместе с журналом, поэтому с открытой позицией источник на другой коннектор не переводим

            for (int i = 0; i < tabFutures.Tabs.Count; i++)
            {
                if (tabFutures.Tabs[i].Connector.SecurityClass != futuresSecurity[0].NameClass
                    && tabFutures.Tabs[i].PositionsOpenAll.Count != 0)
                {
                    SendNewLogMessage("По " + tabFutures.Tabs[i].Connector.SecurityName + " есть открытая позиция на другом коннекторе. Источник "
                        + tabSpot.TabName + " не изменён", Logging.LogMessageType.Error);
                    return;
                }
            }

            tabSpot.Connector.ServerType = server.ServerType;
            tabSpot.Connector.ServerFullName = server.ServerNameAndPrefix;
            tabSpot.Connector.TimeFrame = TimeFrame.Min15;
            tabSpot.Connector.SecurityName = spotSecurity.Name;
            tabSpot.Connector.SecurityClass = spotSecurity.NameClass;
            tabSpot.Connector.PortfolioName = portfolio.Number;

            tabFutures.SecuritiesClass = futuresSecurity[0].NameClass;
            tabFutures.TimeFrame = TimeFrame.Min15;
            tabFutures.PortfolioName = portfolio.Number;
            tabFutures.ServerType = server.ServerType;
            tabFutures.ServerName = server.ServerNameAndPrefix;

            tabFutures.CandleCreateMethodType = CandleCreateMethodType.Simple.ToString();
            ((Simple)tabFutures.CandleSeriesRealization).TimeFrame = TimeFrame.Min15;
            ((Simple)tabFutures.CandleSeriesRealization).TimeFrameParameter.ValueString = TimeFrame.Min15.ToString();

            List<ActivatedSecurity> securitiesToScreener = new List<ActivatedSecurity>();

            for (int i = 0;i < futuresSecurity.Count;i++)
            {
                ActivatedSecurity sec = new ActivatedSecurity();
                sec.SecurityClass = futuresSecurity[i].NameClass;
                sec.SecurityName = futuresSecurity[i].Name;
                sec.IsOn = true;
                securitiesToScreener.Add(sec);
            }

            for(int i = 0;i < securitiesToScreener.Count;i++)
            {
                ActivatedSecurity oldSecurity = tabFutures.SecuritiesNames.Find(s => s.SecurityName == securitiesToScreener[i].SecurityName);

                if (oldSecurity == null)
                {
                    tabFutures.SecuritiesNames.Add(securitiesToScreener[i]);
                }
                else
                { // контракт мог остаться от другого коннектора, где класс называется иначе
                    oldSecurity.SecurityClass = securitiesToScreener[i].SecurityClass;
                }
            }

            tabFutures.SaveSettings();
            tabFutures.NeedToReloadTabs = true;
        }

        private decimal GetAutoCoeff(Security security, DateTime time)
        {
            decimal coeff = 1;

            if (security.Name.Contains("MGNT") == false
                && security.Name.Contains("VTB") == false
                && security.Name.Contains("GMKN") == false)
            {
                for (int i = 0; i < security.Decimals; i++)
                {
                    coeff = coeff * 10;
                }
            }
            else if (security.Name.Contains("VTB") == true)
            {
                if (time.Year < 2024
                    || (time.Year == 2024 && time.Month < 7)
                    || (time.Year == 2024 && time.Month == 7 && time.Day < 15))
                {
                    coeff = 20;
                }
                else
                {
                    coeff = 100;
                }
            }
            else if (security.Name.Contains("GMKN") == true)
            {
                if (time.Year < 2024
                    || (time.Year == 2024 && time.Month < 4)
                    || (time.Year == 2024 && time.Month == 4 && time.Day < 4))
                {
                    coeff = 100;
                }
                else
                {
                    coeff = 10;
                }
            }

            return coeff;
        }

        private DateTime GetFuturesExpiration(Security security)
        {
            if (security == null)
            {
                return DateTime.MinValue;
            }

            DateTime expiration = security.Expiration;

            if (StartProgram != StartProgram.IsTester
                || expiration == DateTime.MinValue)
            {
                return expiration;
            }

            // в тестере экспирация бумаги - время последней свечи в файле.
            // У контрактов, данные по которым идут до конца сета, она одинаковая (SRZ6, SRH7, SRM7),
            // поэтому для них считаем экспирацию по коду контракта

            List<IServer> servers = ServerMaster.GetServers();

            if (servers == null
                || servers.Count == 0)
            {
                return expiration;
            }

            TesterServer testerServer = servers[0] as TesterServer;

            if (testerServer == null
                || expiration < testerServer.TimeMax.AddDays(-7))
            {
                return expiration;
            }

            string name = security.Name.Replace(".txt", "");

            if (name.Length != 4
                || char.IsDigit(name[3]) == false)
            {
                return expiration;
            }

            int month = "FGHJKMNQUVXZ".IndexOf(name[2]) + 1;

            if (month == 0)
            {
                return expiration;
            }

            int yearDigit = name[3] - '0';

            for (int year = expiration.Year - 1; year <= expiration.Year + 10; year++)
            {
                if (year % 10 != yearDigit)
                {
                    continue;
                }

                // последний день торгов - четверг перед третьей пятницей месяца

                DateTime day = new DateTime(year, month, 1);

                while (day.DayOfWeek != DayOfWeek.Friday)
                {
                    day = day.AddDays(1);
                }

                DateTime lastTradeDay = day.AddDays(13).AddHours(18).AddMinutes(45);

                if (lastTradeDay.Date >= expiration.Date)
                {
                    return lastTradeDay;
                }
            }

            return expiration;
        }

        #endregion

        #region SetSecurities in tester

        private void ButtonAutoDeployTester_UserClickOnButtonEvent()
        {
            SetTesterSecurities();
        }

        public void SetTesterSecurities()
        {
            AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.ConvertToLocString(
                "Eng:Auto deploy will set the securities from the set selected in the tester to the sources. Current sources settings will be overwritten. Continue_" +
                "Ru:Авто-развёртывание пропишет в источники бумаги из выбранного в тестере сета. Текущие настройки источников будут перезаписаны. Продолжить_"));

            ui.ShowDialog();

            if (ui.UserAcceptAction == false)
            {
                return;
            }

            List<IServer> servers = ServerMaster.GetServers();

            if (servers == null
                || servers.Count == 0
                || servers[0].ServerType != ServerType.Tester)
            {
                SendNewLogMessage("Сначала подключите тестер", Logging.LogMessageType.Error);
                return;
            }

            IServer server = servers[0];

            List<Security> securitiesAll = server.Securities;

            if (securitiesAll == null
                || securitiesAll.Count == 0)
            {
                SendNewLogMessage("В тестере не найдены бумаги. Сначала выберите сет и дождитесь загрузки", Logging.LogMessageType.Error);
                return;
            }

            if (server.Portfolios == null
                || server.Portfolios.Count == 0)
            {
                SendNewLogMessage("В тестере не найден портфель", Logging.LogMessageType.Error);
                return;
            }

            Portfolio myPortfolio = server.Portfolios[0];

            Security spotSber = securitiesAll.Find(s => s.Name == "SBER.txt");
            List<Security> futuresSber =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("SRH") || s.Name.StartsWith("SRM")
                || s.Name.StartsWith("SRZ") || s.Name.StartsWith("SRU"));

            SetSecuritiesInTester(_base1, _futs1, spotSber, futuresSber, myPortfolio, server, _contangoCoefficient1);

            Security spotSberPref = securitiesAll.Find(s => s.Name == "SBERP.txt");
            List<Security> futuresSberPref =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("SPH") || s.Name.StartsWith("SPM")
                || s.Name.StartsWith("SPZ") || s.Name.StartsWith("SPU"));

            SetSecuritiesInTester(_base2, _futs2, spotSberPref, futuresSberPref, myPortfolio, server, _contangoCoefficient2);

            Security spotGazp = securitiesAll.Find(s => s.Name == "GAZP.txt");
            List<Security> futuresGazp =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("GZH") || s.Name.StartsWith("GZM")
                || s.Name.StartsWith("GZZ") || s.Name.StartsWith("GZU"));

            SetSecuritiesInTester(_base3, _futs3, spotGazp, futuresGazp, myPortfolio, server, _contangoCoefficient3);

            Security spotRosn = securitiesAll.Find(s => s.Name == "ROSN.txt");
            List<Security> futuresRosn =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("RNH") || s.Name.StartsWith("RNM")
                || s.Name.StartsWith("RNZ") || s.Name.StartsWith("RNU"));

            SetSecuritiesInTester(_base4, _futs4, spotRosn, futuresRosn, myPortfolio, server, _contangoCoefficient4);

            Security spotLkoh = securitiesAll.Find(s => s.Name == "LKOH.txt");
            List<Security> futuresLkoh =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("LKH") || s.Name.StartsWith("LKM")
                || s.Name.StartsWith("LKZ") || s.Name.StartsWith("LKU"));

            SetSecuritiesInTester(_base5, _futs5, spotLkoh, futuresLkoh, myPortfolio, server, _contangoCoefficient5);

            Security spotVtb = securitiesAll.Find(s => s.Name == "VTBR.txt");
            List<Security> futuresVtb =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("VBH") || s.Name.StartsWith("VBM")
                || s.Name.StartsWith("VBZ") || s.Name.StartsWith("VBU"));

            SetSecuritiesInTester(_base6, _futs6, spotVtb, futuresVtb, myPortfolio, server, _contangoCoefficient6);

            Security spotNvtk = securitiesAll.Find(s => s.Name == "NVTK.txt");
            List<Security> futuresNvtk =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("NVH") || s.Name.StartsWith("NVM")
                || s.Name.StartsWith("NVZ") || s.Name.StartsWith("NVU"));

            SetSecuritiesInTester(_base7, _futs7, spotNvtk, futuresNvtk, myPortfolio, server, _contangoCoefficient7);

            Security spotAlrs = securitiesAll.Find(s => s.Name == "ALRS.txt");
            List<Security> futuresAlrs =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("ALH") || s.Name.StartsWith("ALM")
                || s.Name.StartsWith("ALZ") || s.Name.StartsWith("ALU"));

            SetSecuritiesInTester(_base8, _futs8, spotAlrs, futuresAlrs, myPortfolio, server, _contangoCoefficient8);

            Security spotAflt = securitiesAll.Find(s => s.Name == "AFLT.txt");
            List<Security> futuresAflt =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("AFH") || s.Name.StartsWith("AFM")
                || s.Name.StartsWith("AFZ") || s.Name.StartsWith("AFU"));

            SetSecuritiesInTester(_base9, _futs9, spotAflt, futuresAflt, myPortfolio, server, _contangoCoefficient9);

            Security spotMgnt = securitiesAll.Find(s => s.Name == "MGNT.txt");
            List<Security> futuresMgnt =
                securitiesAll.FindAll(s =>
                s.Name.StartsWith("MNH") || s.Name.StartsWith("MNM")
                || s.Name.StartsWith("MNZ") || s.Name.StartsWith("MNU"));

            SetSecuritiesInTester(_base10, _futs10, spotMgnt, futuresMgnt, myPortfolio, server, _contangoCoefficient10);
        }

        private void SetSecuritiesInTester(BotTabSimple tabSpot, BotTabScreener tabFutures,
            Security spotSecurity, List<Security> futuresSecurity, Portfolio portfolio, IServer server,
            StrategyParameterDecimal coeffParam)
        {
            if (spotSecurity == null
                || futuresSecurity == null
                || futuresSecurity.Count == 0)
            {
                return;
            }

            TimeFrame timeFrame = TimeFrame.Min15;

            if (Enum.TryParse(_testerDeployTimeFrame.ValueString, out TimeFrame parsedFrame))
            {
                timeFrame = parsedFrame;
            }

            tabSpot.Connector.ServerType = server.ServerType;
            tabSpot.Connector.ServerFullName = server.ServerNameAndPrefix;
            tabSpot.Connector.TimeFrame = timeFrame;
            tabSpot.Connector.SecurityName = spotSecurity.Name;
            tabSpot.Connector.SecurityClass = spotSecurity.NameClass;
            tabSpot.Connector.PortfolioName = portfolio.Number;
            tabSpot.Connector.CommissionType = CommissionType.Percent;
            tabSpot.Connector.CommissionValue = 0.04m;

            tabFutures.SecuritiesClass = futuresSecurity[0].NameClass;
            tabFutures.TimeFrame = timeFrame;
            tabFutures.PortfolioName = portfolio.Number;
            tabFutures.ServerType = server.ServerType;
            tabFutures.ServerName = server.ServerNameAndPrefix;
            tabFutures.CommissionType = CommissionType.Percent;
            tabFutures.CommissionValue = 0.04m;

            tabFutures.CandleCreateMethodType = CandleCreateMethodType.Simple.ToString();
            ((Simple)tabFutures.CandleSeriesRealization).TimeFrame = timeFrame;
            ((Simple)tabFutures.CandleSeriesRealization).TimeFrameParameter.ValueString = timeFrame.ToString();

            List<ActivatedSecurity> securitiesToScreener = new List<ActivatedSecurity>();

            for (int i = 0; i < futuresSecurity.Count; i++)
            {
                ActivatedSecurity sec = new ActivatedSecurity();
                sec.SecurityClass = futuresSecurity[i].NameClass;
                sec.SecurityName = futuresSecurity[i].Name;
                sec.IsOn = true;
                securitiesToScreener.Add(sec);
            }

            for (int i = 0; i < securitiesToScreener.Count; i++)
            {
                if (tabFutures.SecuritiesNames.Find(s => s.SecurityName == securitiesToScreener[i].SecurityName) == null)
                {
                    tabFutures.SecuritiesNames.Add(securitiesToScreener[i]);
                }
            }

            tabFutures.SaveSettings();
            tabFutures.NeedToReloadTabs = true;

            DateTime coeffTime = DateTime.Now;

            TesterServer testerServer = server as TesterServer;

            if (testerServer != null
                && testerServer.TimeStart != DateTime.MinValue)
            {
                coeffTime = testerServer.TimeStart;
            }

            coeffParam.ValueDecimal = GetAutoCoeff(spotSecurity, coeffTime);
        }

        #endregion

    }

    public class ContangoValue
    {
        public string SecurityName;

        public decimal ContangoPercent;

        public DateTime LastTimeUpdate;

    }

    public class LastTradeTimeValue
    {
        public string SecurityName;

        public DateTime Time;

    }
}
