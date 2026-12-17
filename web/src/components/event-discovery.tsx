"use client";

import { useMemo, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import {
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  MapPin,
  Search,
  Ticket,
  X,
} from "lucide-react";
import type { EventSummary } from "@/lib/events";

const PAGE_SIZE = 9;

function formatEventDate(value: string) {
  const date = new Date(value);

  if (Number.isNaN(date.getTime())) {
    return "Date to be confirmed";
  }

  return new Intl.DateTimeFormat("en-ZA", {
    day: "numeric",
    month: "short",
    year: "numeric",
    timeZone: "Africa/Johannesburg",
  }).format(date);
}

type EventDiscoveryProps = {
  events: EventSummary[];
};

export function EventDiscovery({ events }: EventDiscoveryProps) {
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);

  const filteredEvents = useMemo(() => {
    const query = search.trim().toLocaleLowerCase("en-ZA");

    if (!query) return events;

    return events.filter((event) =>
      [event.name, event.venue]
        .filter(Boolean)
        .some((value) => value.toLocaleLowerCase("en-ZA").includes(query)),
    );
  }, [events, search]);

  const pageCount = Math.max(1, Math.ceil(filteredEvents.length / PAGE_SIZE));
  const currentPage = Math.min(page, pageCount);
  const visibleEvents = filteredEvents.slice(
    (currentPage - 1) * PAGE_SIZE,
    currentPage * PAGE_SIZE,
  );

  function updateSearch(value: string) {
    setSearch(value);
    setPage(1);
  }

  return (
    <>
      <div className="event-discovery-toolbar">
        <label className="event-search-box">
          <Search size={19} aria-hidden="true" />
          <span className="sr-only">Search events by name or venue</span>
          <input
            type="search"
            value={search}
            onChange={(event) => updateSearch(event.target.value)}
            placeholder="Search events or venues..."
            autoComplete="off"
          />
          {search && (
            <button
              type="button"
              className="event-search-clear"
              onClick={() => updateSearch("")}
              aria-label="Clear event search"
            >
              <X size={17} />
            </button>
          )}
        </label>

        <p className="event-results-count" aria-live="polite">
          <strong>{filteredEvents.length}</strong>{" "}
          {filteredEvents.length === 1 ? "event" : "events"} found
        </p>
      </div>

      {visibleEvents.length > 0 ? (
        <div className="event-grid">
          {visibleEvents.map((event, index) => (
            <Link
              className="event-card"
              href={`/events/${event.id}`}
              key={event.id}
            >
              <div className={`event-card-art event-art-${index % 3}`}>
                {event.coverImageUrl ? (
                  <Image
                    src={event.coverImageUrl}
                    alt={`${event.name} event cover`}
                    fill
                    sizes="(max-width: 680px) 100vw, (max-width: 900px) 50vw, 33vw"
                    className="event-cover-image"
                    unoptimized
                  />
                ) : (
                  <>
                    <span className="event-art-kicker">GIGGATE PRESENTS</span>
                    <span className="event-art-symbol">
                      <Ticket size={43} strokeWidth={1.1} />
                    </span>
                    <span className="event-art-index">
                      {String((currentPage - 1) * PAGE_SIZE + index + 1).padStart(2, "0")}
                    </span>
                    <span className="event-art-bottom">LIVE EXPERIENCES</span>
                  </>
                )}
              </div>

              <div className="event-card-content">
                <span className="event-tag">
                  <span className="event-tag-dot" /> Tickets & event info
                </span>
                <h3>{event.name}</h3>
                <p className="event-venue">
                  <MapPin size={14} /> {event.venue}
                </p>
                <div className="event-meta">
                  <span><CalendarDays size={14} /> Sales open</span>
                  <span>{formatEventDate(event.salesStart)}</span>
                </div>
                <span className="event-card-action">
                  View event <ChevronRight size={15} />
                </span>
              </div>
            </Link>
          ))}
        </div>
      ) : (
        <div className="event-search-empty">
          <div className="empty-state-icon"><Search size={23} /></div>
          <h3>No matching events found</h3>
          <p>Try another event name or venue.</p>
          <button
            type="button"
            className="secondary-button"
            onClick={() => updateSearch("")}
          >
            Clear search
          </button>
        </div>
      )}

      {filteredEvents.length > PAGE_SIZE && (
        <nav className="event-pagination" aria-label="Event result pages">
          <button
            type="button"
            className="event-page-button"
            onClick={() => setPage((current) => Math.max(1, current - 1))}
            disabled={currentPage === 1}
          >
            <ChevronLeft size={17} /> Previous
          </button>

          <span className="event-page-status">
            Page <strong>{currentPage}</strong> of <strong>{pageCount}</strong>
          </span>

          <button
            type="button"
            className="event-page-button"
            onClick={() => setPage((current) => Math.min(pageCount, current + 1))}
            disabled={currentPage === pageCount}
          >
            Next <ChevronRight size={17} />
          </button>
        </nav>
      )}
    </>
  );
}
