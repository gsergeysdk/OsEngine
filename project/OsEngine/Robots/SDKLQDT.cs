using OsEngine.Attributes;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Attributes;
using OsEngine.OsTrader.Panels.Tab;
using System;
using System.Collections.Generic;
using System.Text;

namespace OsEngine.Robots
{
    [Bot("SDKLQDT")] // We create an attribute so that we don't write anything to the BotFactory
    public class SDKLQDT : BotPanel
    {
        private BotTabSimple _tab;

        // Basic Settings
        [Parameter("Off", new[] { "Off", "On" })]
        private StrategyParameterString Regime;
        [Parameter("rub")]
        public StrategyParameterString TradeAssetInPortfolio;
        [Parameter(5000, 0, 20, 1, "Minimum money value")]
        private StrategyParameterDecimal minMoney;
        [Parameter(500, 0, 20, 1, "Minimum money trade")]
        private StrategyParameterDecimal minMoneyTrade;
        [Parameter(500.0, "Max count lots for trade")]
        private StrategyParameterDecimal maxCountForTrade;

        // Reaction to a rejected buy order. The broker can refuse a purchase when the
        // planned evening variation margin write-off would make the cash balance negative.
        // In that case we temporary raise the money reserve for the rest of the day.
        [Parameter(2, 1, 10, 1, "Min money multiplier on order error")]
        private StrategyParameterDecimal minMoneyErrorMultiplier;
        [Parameter(16, 1, 1024, 1, "Max min money multiplier")]
        private StrategyParameterDecimal minMoneyMaxMultiplier;

        // FinamGrpc only: the broker includes the fund itself in the blocked funds at this rate,
        // so every trade changes them too. 0 - do not take it into account.
        [Parameter(10.0, 0, 100, 1, "Fund margin rate % (FinamGrpc)")]
        private StrategyParameterDecimal fundMarginRate;

        [Parameter(false)]
        private StrategyParameterBool showErrorMessage;

        // Diagnostics: dump the whole FinamGrpc portfolio to the log on every finished candle
        [Parameter(true, "Log FinamGrpc portfolio")]
        private StrategyParameterBool logFinamGrpcPortfolio;

        // Trade periods
        private NonTradePeriods _tradePeriodsSettings;
        private StrategyParameterButton _tradePeriodsShowDialogButton;

        public SDKLQDT(string name, StartProgram startProgram) : base(name, startProgram)
        {
            TabCreate(BotTabType.Simple);
            _tab = TabsSimple[0];

            _tradePeriodsSettings = new NonTradePeriods(name);
            _tradePeriodsSettings.Load();

            _tradePeriodsShowDialogButton = CreateParameterButton("Non trade periods");
            _tradePeriodsShowDialogButton.UserClickOnButtonEvent += _tradePeriodsShowDialogButton_UserClickOnButtonEvent;

            // Subscribe to the indicator update event
            ParametrsChangeByUser += _ParametrsChangeByUser;

            // Subscribe to the candle finished event
            _tab.CandleFinishedEvent += _tab_CandleFinishedEvent;

            // Subscribe to the order state event to catch order rejections
            _tab.OrderUpdateEvent += _tab_OrderUpdateEvent;

            // Subscribe to receive events/commands from Telegram
            ServerTelegram.GetServer().TelegramCommandEvent += TelegramCommandHandler;
        }

        private void _tradePeriodsShowDialogButton_UserClickOnButtonEvent()
        {
            _tradePeriodsSettings.ShowDialog();
        }

        private void _ParametrsChangeByUser()
        {
        }

        public override string GetNameStrategyType()
        {
            return "SDKLQDT";
        }

        public override void ShowIndividualSettingsDialog()
        {
        }

        private string _lastRegime = BotTradeRegime.Off.ToString();
        private void TelegramCommandHandler(string botName, Command cmd)
        {
            if (botName != null && !NameStrategyUniq.Equals(botName))
                return;

            if (cmd == Command.StopAllBots || cmd == Command.StopBot)
            {
                _lastRegime = Regime;
                Regime.ValueString = BotTradeRegime.Off.ToString();

                SendNewLogMessage($"Changed Bot {_tab.TabName} Regime to {Regime.ValueString} " +
                                  $"by telegram command {cmd}", LogMessageType.User);
            }
            else if ((cmd == Command.StartAllBots || cmd == Command.StartBot) &&
                Regime.ValueString == BotTradeRegime.Off.ToString())
            {
                if (_lastRegime != BotTradeRegime.Off.ToString())
                    Regime.ValueString = _lastRegime;
                else
                    Regime.ValueString = BotTradeRegime.On.ToString();

                //changing bot mode to its previous state or On
                SendNewLogMessage($"Changed bot {_tab.TabName} mode to state {Regime.ValueString} " +
                                  $"by telegram command {cmd}", LogMessageType.User);
            }
            else if (cmd == Command.CancelAllActiveOrders)
            {
                //Some logic for cancel all active orders
            }
            else if (cmd == Command.GetStatus)
            {

                int count = 0;
                decimal profit = 0;
                decimal inputs = 0;
                decimal freeMoney = 0;
                decimal fullMoney = 0;
                decimal unrealizedPnl = 0;

                Journal.Journal curJournal = _tab.GetJournal();

                for (int i2 = 0; i2 < curJournal.OpenPositions.Count; i2++)
                {
                    Position position = curJournal.OpenPositions[i2];
                    count++;
                    profit += position.ProfitPortfolioAbs;
                    inputs += position.OpenVolume * position.EntryPrice * position.Lots;
                }

                Portfolio myPortfolio = _tab.Portfolio;
                if (myPortfolio != null)
                {
                    fullMoney = myPortfolio.ValueCurrent;
                    unrealizedPnl = myPortfolio.UnrealizedPnl;
                    List<PositionOnBoard> positionOnBoard = myPortfolio.GetPositionOnBoard();
                    if (positionOnBoard != null)
                    {
                        for (int i = 0; i < positionOnBoard.Count; i++)
                        {
                            if (positionOnBoard[i].SecurityNameCode == TradeAssetInPortfolio.ValueString)
                                freeMoney = positionOnBoard[i].ValueCurrent;
                        }
                    }
                }

                SendNewLogMessage($"\nBot {_tab.TabName} is {Regime.ValueString}.\n" +
                                  $"Server Status - {(_tab.ServerStatus)}.\n" +
                                  $"Positions count {count}.\n" +
                                  $"Total invested {inputs.ToString("F2")}.\n" +
                                  $"Profit for all {profit.ToString("F2")}.\n" +
                                  $"Portfolio full money {fullMoney.ToString("F2")}.\n" +
                                  $"Portfolio varmarge money {unrealizedPnl.ToString("F2")}.\n" +
                                  $"Portfolio free money {freeMoney.ToString("F2")}.\n" +
                                  $"Minimum money value {(minMoney.ValueDecimal * _minMoneyMultiplier).ToString("F2")}.\n"
                                  , LogMessageType.User);
            }
        }

        // Temporary money reserve multiplier. It grows on every rejected buy order
        // and is dropped back to 1 when a new day begins.
        private decimal _minMoneyMultiplier = 1m;
        private DateTime _minMoneyMultiplierDay = DateTime.MinValue;

        // Money reserve that must stay untouched on the account right now
        private decimal GetCurrentMinMoney(DateTime time)
        {
            DropMinMoneyMultiplierOnNewDay(time);

            return minMoney.ValueDecimal * _minMoneyMultiplier;
        }

        // The temporary reserve lives until the end of the day only
        private void DropMinMoneyMultiplierOnNewDay(DateTime time)
        {
            if (_minMoneyMultiplier == 1m)
                return;

            if (time == DateTime.MinValue
                || time.Date == _minMoneyMultiplierDay)
                return;

            _minMoneyMultiplier = 1m;
            _minMoneyMultiplierDay = DateTime.MinValue;

            SendNewLogMessage($"New day. Minimum money value is back to {minMoney.ValueDecimal}",
                LogMessageType.System);
        }

        // Order state event. We are looking for rejected buy orders here.
        // The broker refuses a purchase when the money left after the planned
        // variation margin write-off would go negative, so we raise the reserve.
        private void _tab_OrderUpdateEvent(Order order)
        {
            if (order == null
                || order.State != OrderStateType.Fail
                || order.Side != Side.Buy)
                return;

            DateTime time = _tab.TimeServerCurrent;

            if (time == DateTime.MinValue)
                time = order.TimeCreate;

            DropMinMoneyMultiplierOnNewDay(time);

            decimal errorMultiplier = minMoneyErrorMultiplier.ValueDecimal;

            if (errorMultiplier < 1m)
                errorMultiplier = 1m;

            decimal maxMultiplier = minMoneyMaxMultiplier.ValueDecimal;

            if (maxMultiplier < 1m)
                maxMultiplier = 1m;

            decimal newMultiplier = _minMoneyMultiplier * errorMultiplier;

            if (newMultiplier > maxMultiplier)
                newMultiplier = maxMultiplier;

            if (time != DateTime.MinValue)
                _minMoneyMultiplierDay = time.Date;

            if (newMultiplier == _minMoneyMultiplier)
            {
                if (showErrorMessage.ValueBool)
                    SendNewLogMessage($"Buy order {order.NumberUser} rejected. " +
                                  $"Minimum money value is already at its limit " +
                                  $"{minMoney.ValueDecimal * _minMoneyMultiplier}", LogMessageType.Error);
                return;
            }

            _minMoneyMultiplier = newMultiplier;
            if (showErrorMessage.ValueBool)
                SendNewLogMessage($"Buy order {order.NumberUser} rejected. " +
                              $"Minimum money value raised to " +
                              $"{minMoney.ValueDecimal * _minMoneyMultiplier} until the end of the day",
                LogMessageType.Error);
        }

        // Funds that the broker has already blocked and that cannot be spent.
        // Transaq and FinamGrpc keep them out of the currency position, so they have to be
        // subtracted by hand. Other connectors report the position net of them.
        // FinamGrpc: ValueBlocked is the initial margin of the account, mostly futures margin.
        private decimal GetBlockedMoney(Portfolio portfolio)
        {
            if (_tab.Connector == null
                || (_tab.Connector.ServerType != ServerType.Transaq
                    && _tab.Connector.ServerType != ServerType.FinamGrpc))
                return 0;

            decimal blockedMoney = portfolio.ValueBlocked;

            if (blockedMoney < 0m)
                return 0;

            return blockedMoney;
        }

        // Money to trade so that free money comes to the reserve in one step.
        // A fund trade of X also changes the blocked funds by X * rate, so the free money
        // changes by X * (1 + rate). Without it the robot overshoots and trades back on the next candle.
        private decimal GetTradeMoney(decimal freeMoney)
        {
            if (_tab.Connector == null
                || _tab.Connector.ServerType != ServerType.FinamGrpc
                || fundMarginRate.ValueDecimal <= 0m)
                return freeMoney;

            return freeMoney / (1m + fundMarginRate.ValueDecimal / 100m);
        }

        // Diagnostics for FinamGrpc: what the connector really puts into the portfolio.
        // Needed to decide whether blocked funds have to be subtracted by hand as for Transaq.
        private void LogFinamGrpcPortfolio()
        {
            if (logFinamGrpcPortfolio.ValueBool == false
                || _tab.Connector == null
                || _tab.Connector.ServerType != ServerType.FinamGrpc)
                return;

            Portfolio portfolio = _tab.Portfolio;

            if (portfolio == null)
            {
                SendNewLogMessage("FinamGrpc portfolio: no portfolio", LogMessageType.System);
                return;
            }

            StringBuilder text = new StringBuilder();
            text.Append("FinamGrpc portfolio " + portfolio.Number
                + ". Time " + _tab.TimeServerCurrent.ToString("dd.MM.yyyy HH:mm:ss") + "\n");
            text.Append("ServerType " + portfolio.ServerType
                + ", ServerUniqueName " + portfolio.ServerUniqueName + "\n");
            text.Append("ValueBegin " + portfolio.ValueBegin + "\n");
            text.Append("ValueCurrent (Equity) " + portfolio.ValueCurrent + "\n");
            text.Append("ValueBlocked " + portfolio.ValueBlocked + "\n");
            text.Append("ValueLiquidCash (AvailableCash) " + portfolio.ValueLiquidCash + "\n");
            text.Append("UnrealizedPnl " + portfolio.UnrealizedPnl + "\n");

            List<PositionOnBoard> positions = portfolio.GetPositionOnBoard();

            if (positions == null)
            {
                text.Append("PositionOnBoard: null");
            }
            else
            {
                text.Append("PositionOnBoard count " + positions.Count);

                for (int i = 0; i < positions.Count; i++)
                {
                    PositionOnBoard position = positions[i];

                    if (position == null)
                        continue;

                    text.Append("\n  " + position.SecurityNameCode
                        + " class " + position.SecurityNameClass
                        + ", portfolio " + position.PortfolioName
                        + ": ValueBegin " + position.ValueBegin
                        + ", ValueCurrent " + position.ValueCurrent
                        + ", ValueBlocked " + position.ValueBlocked
                        + ", UnrealizedPnl " + position.UnrealizedPnl);
                }
            }

            SendNewLogMessage(text.ToString(), LogMessageType.System);
        }

        // Logic
        // Candle Finished Event
        private void _tab_CandleFinishedEvent(List<Candle> candles)
        {
            LogFinamGrpcPortfolio();

            // If the robot is turned off, exit the event handler
            if (Regime.ValueString == "Off")
                return;

            if (_tradePeriodsSettings.CanTradeThisTime(_tab.TimeServerCurrent) == false)
            {
                return;
            }

            Portfolio myPortfolio = _tab.Portfolio;

            if (myPortfolio == null)
            {
                if (showErrorMessage.ValueBool)
                    SendNewLogMessage("No portfolio, exit!!!", Logging.LogMessageType.Error);
                return;
            }

            List<PositionOnBoard> positionOnBoard = myPortfolio.GetPositionOnBoard();

            if (positionOnBoard == null)
            {
                if (showErrorMessage.ValueBool)
                    SendNewLogMessage("No posions in portfolio, exit!!!", Logging.LogMessageType.Error);
                return;
            }

            decimal fullMoney = 0;
            decimal lqdtCount = 0;
            decimal lqdtMoney = 0;
            decimal unrealizedPnl = myPortfolio.UnrealizedPnl;

            for (int i = 0; i < positionOnBoard.Count; i++)
            {
                if (positionOnBoard[i].SecurityNameCode == _tab.Security.Name)
                    lqdtCount = positionOnBoard[i].ValueCurrent;
                if (positionOnBoard[i].SecurityNameCode == TradeAssetInPortfolio.ValueString)
                    fullMoney = positionOnBoard[i].ValueCurrent;
            }

            // Transaq and FinamGrpc report the currency position without the blocked funds, so the robot
            // sees more money than it can really spend and takes too much into the position
            decimal blockedMoney = GetBlockedMoney(myPortfolio);

            if (blockedMoney > 0m)
            {
                fullMoney -= blockedMoney;

                if (showErrorMessage.ValueBool)
                    SendNewLogMessage($"Blocked money {blockedMoney} subtracted, free money is {fullMoney}",
                        LogMessageType.System);
            }

            fullMoney -= GetCurrentMinMoney(_tab.TimeServerCurrent);
            if (unrealizedPnl > 0m)
                fullMoney -= unrealizedPnl;
            lqdtMoney = lqdtCount * _tab.PriceBestBid;

            decimal tradeMoney = GetTradeMoney(fullMoney);

            decimal qty = (tradeMoney > 0 ? (tradeMoney / _tab.PriceBestAsk) : (-tradeMoney / _tab.PriceBestBid)) / _tab.Security.Lot;
            qty = Math.Round(qty, _tab.Security.DecimalsVolume, MidpointRounding.ToNegativeInfinity);
            // Не торгуем если объем меньше минимального, или если увеличение резерва денег привело к отрицательному значению
            if (Math.Abs(fullMoney) < minMoneyTrade || (fullMoney < 0m && _minMoneyMultiplier > 1m))
                return;

            if (fullMoney < 0 && lqdtMoney < -tradeMoney)
            {
                if (showErrorMessage.ValueBool)
                    SendNewLogMessage("Not enough quantity for sale !!!", Logging.LogMessageType.Error);
                qty = lqdtCount;
            }

            if (fullMoney > 0 && qty > 1m)
            {
                List<Position> openPositions = _tab.PositionsOpenAll;
                if (openPositions != null && openPositions.Count != 0)
                    _tab.BuyAtMarketToPosition(openPositions[0], Math.Min(maxCountForTrade.ValueDecimal, qty));
                else
                    _tab.BuyAtMarket(Math.Min(maxCountForTrade.ValueDecimal, qty));
            }
            else
            {
                List<Position> openPositions = _tab.PositionsOpenAll;
                if (openPositions != null && openPositions.Count != 0)
                    _tab.CloseAtMarket(openPositions[0],
                        Math.Min(maxCountForTrade.ValueDecimal, Math.Min(openPositions[0].OpenVolume, qty)));
            }
        }

    }
}