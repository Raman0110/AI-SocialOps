import { useEffect, useMemo, useState } from "react";
import { Alert, Input, Select } from "antd";
import { Panel, SkeletonRows } from "../../../shared/ui";
import { CustomerList } from "../components/CustomerList";
import { CustomerProfile } from "../components/CustomerProfile";
import {
  defaultCustomerDataSource,
  type CustomerDataSource,
} from "../services/customerDataSource";
import type { Customer, CustomerSegment } from "../types/customers";

interface CustomersPageProps {
  onOpenInbox: () => void;
  dataSource?: CustomerDataSource;
}

export function CustomersPage({
  onOpenInbox,
  dataSource = defaultCustomerDataSource,
}: CustomersPageProps) {
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [selectedCustomerId, setSelectedCustomerId] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState("");
  const [segmentFilter, setSegmentFilter] = useState<CustomerSegment | "All">("All");
  const [detailOpen, setDetailOpen] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const filteredCustomers = useMemo(() => {
    const normalizedSearchTerm = searchTerm.trim().toLowerCase();

    return customers.filter((customer) => {
      const matchesSearch =
        !normalizedSearchTerm ||
        customer.name.toLowerCase().includes(normalizedSearchTerm) ||
        customer.email.toLowerCase().includes(normalizedSearchTerm) ||
        customer.tags.some((tag) => tag.toLowerCase().includes(normalizedSearchTerm));
      const matchesSegment =
        segmentFilter === "All" || customer.segment === segmentFilter;

      return matchesSearch && matchesSegment;
    });
  }, [customers, searchTerm, segmentFilter]);

  const visibleSelectedCustomerId = useMemo(() => {
    if (
      selectedCustomerId &&
      filteredCustomers.some((customer) => customer.id === selectedCustomerId)
    ) {
      return selectedCustomerId;
    }

    return filteredCustomers[0]?.id ?? null;
  }, [filteredCustomers, selectedCustomerId]);

  const selectedCustomer = useMemo(
    () =>
      customers.find((customer) => customer.id === visibleSelectedCustomerId) ?? null,
    [customers, visibleSelectedCustomerId],
  );

  useEffect(() => {
    async function loadCustomers() {
      try {
        setLoading(true);
        const result = await dataSource.getCustomers();
        setCustomers(result);

        if (result.length > 0) {
          setSelectedCustomerId(result[0].id);
        }
      } catch {
        setError("Unable to load customers.");
      } finally {
        setLoading(false);
      }
    }

    loadCustomers();
  }, [dataSource]);

  if (loading) {
    return (
      <Panel as="div" className="overflow-hidden" aria-busy="true">
        <span className="sr-only">Loading customers...</span>
        <SkeletonRows rows={5} columns={4} />
      </Panel>
    );
  }

  if (error) {
    return (
      <div className="mx-auto max-w-xl pt-10">
        <Alert showIcon type="error" title={error} />
      </div>
    );
  }

  return (
    <div className="grid h-[calc(100vh-88px)] grid-cols-1 grid-rows-[minmax(0,1fr)] gap-4 sm:h-[calc(100vh-104px)] lg:grid-cols-[360px_minmax(0,1fr)]">
      <Panel as="aside" className="flex min-h-0 flex-col overflow-hidden">
        <div className="shrink-0 border-b border-line px-4 py-3">
          <h2 className="m-0 text-sm font-semibold text-fg">Customers</h2>
          <p className="tnum m-0 text-xs text-fg-muted">
            {filteredCustomers.length} of {customers.length} customer profiles
          </p>

          <Input.Search
            value={searchTerm}
            onChange={(event) => setSearchTerm(event.target.value)}
            placeholder="Search by name, email, or tag"
            className="mt-3"
            allowClear
          />

          <Select
            aria-label="Filter by segment"
            value={segmentFilter}
            onChange={(value) => setSegmentFilter(value)}
            className="mt-2 w-full"
            options={[
              { value: "All", label: "All segments" },
              { value: "VIP", label: "VIP" },
              { value: "Repeat buyer", label: "Repeat buyer" },
              { value: "New lead", label: "New lead" },
              { value: "At risk", label: "At risk" },
            ]}
          />
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto">
          <CustomerList
            customers={filteredCustomers}
            selectedCustomerId={visibleSelectedCustomerId}
            onSelect={(customerId) => {
              setSelectedCustomerId(customerId);
              setDetailOpen(true);
            }}
          />
        </div>
      </Panel>

      {/* Slide-over below lg, inline column from lg up */}
      <main
        className={`min-h-0 min-w-0 overflow-hidden bg-surface lg:static lg:z-auto lg:block lg:rounded-lg lg:border lg:border-line ${
          detailOpen ? "fixed inset-0 z-40 block" : "hidden"
        }`}
      >
        <CustomerProfile
          customer={selectedCustomer}
          onOpenInbox={onOpenInbox}
          onClose={() => setDetailOpen(false)}
        />
      </main>
    </div>
  );
}
