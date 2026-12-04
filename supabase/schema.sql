create table if not exists public.spots (
    id uuid primary key,
    user_id uuid not null default auth.uid() references auth.users(id) on delete cascade,
    name text not null check (char_length(trim(name)) between 1 and 120),
    area text not null check (area in ('Colorado Springs', 'Denver Metro')),
    category text not null check (category in ('Coffee', 'Restaurant', 'Trail', 'Other')),
    address text not null default '' check (char_length(address) <= 240),
    notes text not null default '' check (char_length(notes) <= 1500),
    visited boolean not null default false,
    rating integer check (rating between 1 and 5 and visited),
    created_at timestamptz not null default now()
);

create index if not exists spots_owner_created on public.spots (user_id, created_at desc);

create table if not exists public.spot_origins (
    user_id uuid primary key default auth.uid() references auth.users(id) on delete cascade,
    home_address text not null default '' check (char_length(home_address) <= 240),
    parents_address text not null default '' check (char_length(parents_address) <= 240)
);

alter table public.spots enable row level security;
alter table public.spot_origins enable row level security;

revoke all on public.spots, public.spot_origins from anon;
grant select, insert, update, delete on public.spots, public.spot_origins to authenticated;

drop policy if exists spots_owner on public.spots;
create policy spots_owner on public.spots for all to authenticated
    using ((select auth.uid()) = user_id)
    with check ((select auth.uid()) = user_id);

drop policy if exists spot_origins_owner on public.spot_origins;
create policy spot_origins_owner on public.spot_origins for all to authenticated
    using ((select auth.uid()) = user_id)
    with check ((select auth.uid()) = user_id);
