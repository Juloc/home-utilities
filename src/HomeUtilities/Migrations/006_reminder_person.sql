-- the monthly reminder is claimed per person (docs/reviews/2026-12-13-FIXES.md, R2): one failed send is retried alone in the next round and nobody is told twice
alter table reminder_sent add column user_id uuid references users(id) on delete cascade;
-- a month already sent as a whole counts as sent for every person there is now
insert into reminder_sent (month, sent_at, user_id) select r.month, r.sent_at, u.id from reminder_sent r cross join users u where r.user_id is null;
delete from reminder_sent where user_id is null;
alter table reminder_sent alter column user_id set not null;
alter table reminder_sent drop constraint reminder_sent_pkey;
alter table reminder_sent add primary key (month, user_id);
