# PoE 2 prices

Hourly Path of Exile 2 currency exchange prices, and a stock-style panel to read them.

- `prices.json`, on the `gh-pages` branch, holds every price. `history.json` holds the last 7 days by the hour.
- `overlay/` holds the floor price overlay for the game.
- `.github/workflows/prices.yml` runs every hour: it fetches prices, builds the panel and publishes both.

Prices come from [poe.ninja](https://poe.ninja/poe2/economy). Fan-made, not affiliated with Grinding Gear Games or poe.ninja.

The overlay download is in [Releases](https://github.com/Arcocha-G/poe2-prices/releases). The panel is at https://arcocha-g.github.io/poe2-prices/.
