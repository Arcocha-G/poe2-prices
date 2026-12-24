# PoE 2 prices

Hourly Path of Exile 2 currency exchange prices, and a stock-style panel to read them.

- `prices.json`, on the `gh-pages` branch, holds every price. `history.json` holds the last 7 days by the hour.
- `overlay/` holds the floor price overlay for the game.
- `.github/workflows/prices.yml` runs every hour: it fetches prices, builds the panel and publishes both. Each run starts the next one after the wait timer of the `hourly` environment (57 minutes).

Prices come from [poe.ninja](https://poe.ninja/poe2/economy). Fan-made, not affiliated with Grinding Gear Games or poe.ninja.

Panel: https://arcocha-g.github.io/poe2-prices/

Overlay download: https://arcocha-g.github.io/poe2-prices/FloorPrices.zip (early version, not yet confirmed in the real game; Windows may warn about an unknown publisher, because it is not signed)

## Loot filter

Follow [Arcocha Money Maker](https://www.pathofexile.com/item-filter/pdDOKnuQ) on the official Path of Exile site. There is nothing to download.

1. Sign in to the Path of Exile site, open the filter and press **Follow**.
2. In the game, choose it in the item filter options.
3. When a new version is published, reload your filters in the game to get it.

It highlights drops by what they sell for, and is built on [NeverSink's filter](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2) (MIT licence).

---

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
