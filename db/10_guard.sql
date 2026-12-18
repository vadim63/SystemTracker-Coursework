SET search_path TO tracker, public;

ALTER TABLE hardware_components
    ADD CONSTRAINT hw_installed_range CHECK (installed_on >= DATE '2000-01-01'),
    ADD CONSTRAINT hw_warranty_range CHECK (warranty_until IS NULL OR warranty_until <= installed_on + 10950),
    ADD CONSTRAINT hw_price_range CHECK (price_rub IS NULL OR price_rub <= 10000000),
    ADD CONSTRAINT hw_text_clean CHECK (model !~ '[[:cntrl:]]'
                                        AND coalesce(serial_number, '') ~ '^[A-Z0-9./_ -]*$'
                                        AND coalesce(specification, '') !~ '[[:cntrl:]]');

ALTER TABLE hardware_components
    ADD CONSTRAINT hw_vendor_clean CHECK (coalesce(vendor, '') !~ '[[:cntrl:]]');

ALTER TABLE incidents
    ADD CONSTRAINT inc_text_range CHECK (title !~ '[[:cntrl:]]'
                                         AND length(description) <= 2000
                                         AND (resolution IS NULL OR length(resolution) <= 2000));

ALTER TABLE maintenance_records
    ADD CONSTRAINT mr_notes_range CHECK (notes IS NULL OR length(notes) <= 1000);

ALTER TABLE administrators
    ADD CONSTRAINT admin_name_clean CHECK (full_name !~ '[[:cntrl:]]');

CREATE OR REPLACE FUNCTION trg_no_future_install() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.installed_on > current_date THEN
        RAISE EXCEPTION 'Дата установки не может быть позже сегодняшней' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER hw_no_future_install
    BEFORE INSERT OR UPDATE OF installed_on ON hardware_components
    FOR EACH ROW EXECUTE FUNCTION trg_no_future_install();
