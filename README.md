# PoE 2 prices

Hourly Path of Exile 2 currency exchange prices, and a stock-style panel to read them.

- `prices.json`, on the `gh-pages` branch, holds every price. `history.json` holds the last 7 days by the hour.
- `overlay/` holds the floor price overlay for the game.
- `.github/workflows/prices.yml` runs every hour: it fetches prices, builds the panel and publishes both.

Prices come from [poe.ninja](https://poe.ninja/poe2/economy). Fan-made, not affiliated with Grinding Gear Games or poe.ninja.

Panel: https://arcocha-g.github.io/poe2-prices/

Overlay download: https://arcocha-g.github.io/poe2-prices/FloorPrices.zip (early version, not yet confirmed in the real game; Windows may warn about an unknown publisher, because it is not signed)

Loot filter: [follow it on the PoE site](https://www.pathofexile.com/item-filter/pdDOKnuQ), or get the hourly file: https://arcocha-g.github.io/poe2-prices/Arcocha-Money-Maker.filter (rebuilt from the prices every hour, on top of [NeverSink's filter](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2), MIT licence)

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
