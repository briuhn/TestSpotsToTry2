# Spots to Try

A private, photo-free list of coffee shops, restaurants, trails, and other places in Colorado Springs and the Denver metro area.

## Run locally

Use Visual Studio's HTTP profile or run `dotnet run --launch-profile http` with the .NET 10 SDK. Blank Supabase settings open a local preview with example spots. Preview edits live in the browser and you can recreate them in your private list after connecting the database.

## Connect your Supabase project

1. Create a Supabase project. Open its SQL Editor and run [supabase/schema.sql](supabase/schema.sql).
2. In **Authentication → Users**, create your email/password user and mark it confirmed. In the authentication settings, turn off public sign-ups. The app exposes a sign-in form for your existing account.
3. Set `Supabase:Url` and `Supabase:PublishableKey` in [wwwroot/appsettings.json](wwwroot/appsettings.json). Use the browser-safe publishable key. The config file is served to the browser, so keep database passwords, secret keys, and service role keys out of it.
4. Run the app and sign in. Supabase saves your spots and starting addresses under your account. Row-level security limits access to the account that owns each record.

## Check drive times

Add either or both starting addresses under **Starting points** and give a spot an address. Each spot links to driving directions from either saved starting point. **Home to parents’ place** opens the route between the two starting points. Google Maps receives the addresses and shows the drive time when you open a directions link.
