-- Yalnızca İşlek veritabanında migration/yönetici bağlantısıyla çalıştırılır.
GRANT USAGE ON SCHEMA islek TO islek_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON
    islek.tenants, islek.memberships, islek.products, islek.parties TO islek_app;
GRANT SELECT ON islek.users, public."__EFMigrationsHistory" TO islek_app;
GRANT INSERT ON islek.users TO islek_app;
GRANT USAGE ON SCHEMA identity TO islek_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA identity TO islek_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA identity TO islek_app;
REVOKE INSERT, UPDATE, DELETE ON identity."__IdentityMigrationsHistory" FROM islek_app;

GRANT SELECT, INSERT ON islek.purchase_returns, islek.purchase_return_lines, islek.purchase_return_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.supplier_refunds, islek.supplier_refund_outbox TO islek_app;

-- Kesinleşmiş belgeler/hareketler yalnızca eklenir ve okunur.
GRANT SELECT, INSERT ON islek.goods_receipts, islek.goods_receipt_lines,
    islek.stock_movements, islek.party_movements, islek.receipt_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.sales, islek.sale_lines, islek.sale_outbox TO islek_app;
GRANT SELECT, INSERT ON islek.sale_due_date_changes TO islek_app;
GRANT SELECT, INSERT ON islek.product_card_changes TO islek_app;
GRANT SELECT, INSERT ON islek.membership_access_changes TO islek_app;

GRANT SELECT, INSERT ON islek.sale_payments, islek.payment_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.sale_returns, islek.sale_return_lines, islek.return_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.sale_refunds, islek.refund_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.supplier_payments, islek.supplier_payment_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.stock_counts, islek.stock_count_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.financial_accounts, islek.account_movements, islek.account_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.account_transfers, islek.transfer_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.pos_commission_expenses TO islek_app;

GRANT SELECT, INSERT ON islek.business_expenses, islek.expense_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.sale_share_links TO islek_app;
GRANT SELECT, INSERT ON islek.card_imports TO islek_app;
GRANT UPDATE (revoked_at_utc, updated_at_utc) ON islek.sale_share_links TO islek_app;
GRANT SELECT, INSERT ON islek.party_statement_share_links TO islek_app;
GRANT UPDATE (revoked_at_utc, updated_at_utc) ON islek.party_statement_share_links TO islek_app;
GRANT SELECT, INSERT ON islek.party_statement_share_access_logs TO islek_app;

GRANT SELECT, INSERT ON islek.cash_counts, islek.cash_count_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.party_opening_balances, islek.party_opening_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.customer_collections, islek.collection_allocations, islek.collection_outbox TO islek_app;

GRANT SELECT, INSERT ON islek.customer_work_states, islek.customer_contacts, islek.customer_payment_promises,
    islek.customer_promise_revisions, islek.customer_follow_ups, islek.customer_work_commands TO islek_app;
GRANT UPDATE (revision, updated_at_utc) ON islek.customer_work_states TO islek_app;
GRANT SELECT, INSERT ON islek.customer_reminder_attempts TO islek_app;
GRANT UPDATE (user_reported_sent_at_utc, updated_at_utc) ON islek.customer_reminder_attempts TO islek_app;
GRANT UPDATE (current_revision, current_status, updated_at_utc) ON islek.customer_payment_promises TO islek_app;
GRANT UPDATE (follow_up_on, action, instruction, contact_id, promise_id, revision, completed_at_utc,
    completed_by_user_id, completion_outcome, completion_note, updated_at_utc) ON islek.customer_follow_ups TO islek_app;
