# First Start Up

After launching Mnema, you'll be greeting with a simple page to pick your password (unless you've opted to disable authentication).

![initial-setup.png](initial-setup.png)

After logging in you'll be thrown on the home page, showing your current and past downloads (none). Start by taking a look at the settings to customize Mnema to download *just* how you like it!

## Forgot your password?

Click *Forgot password?* on the login page. Mnema writes a one-time key to `password-reset.key` in its [persistent storage](Configuration.md) directory (`/persistent` in Docker). Copy the key into the reset page and pick a new password, the file is removed afterwards.
