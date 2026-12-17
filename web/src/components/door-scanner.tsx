"use client";

import { useEffect, useRef, useState } from "react";
import { BrowserMultiFormatReader } from "@zxing/browser";

type DoorEvent = {
  eventId: string;
  name: string;
  role: string;
};

type Props = {
  events: DoorEvent[];
};

type ScanResult = {
  ok: boolean;
  message: string;
};

export function DoorScanner({ events }: Props) {
  const assigned = events.filter((event) => event.role === "DoorStaff");

  const [eventId, setEventId] = useState(assigned[0]?.eventId ?? "");
  const [qrPayload, setQrPayload] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ScanResult | null>(null);
  const [cameraActive, setCameraActive] = useState(false);
  const [cameraStarting, setCameraStarting] = useState(false);
  const [cameraError, setCameraError] = useState("");

  const videoRef = useRef<HTMLVideoElement>(null);
  const controlsRef = useRef<{ stop: () => void } | null>(null);
  const busyRef = useRef(false);
  const lastCameraPayloadRef = useRef("");

  async function submitPayload(payload: string) {
    if (busyRef.current || !eventId || !payload.trim()) return;

    busyRef.current = true;
    setBusy(true);
    setResult(null);

    try {
      const response = await fetch("/api/door/scan", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          eventId,
          qrPayload: payload.trim(),
        }),
      });

      const body = await response.json().catch(() => null);

      if (!response.ok) {
        setResult({
          ok: false,
          message:
            body?.detail ??
            body?.title ??
            "Ticket could not be admitted.",
        });
        return;
      }

      setResult({
        ok: true,
        message: "Ticket admitted successfully. Entry has been recorded.",
      });

      setQrPayload("");
    } catch {
      setResult({
        ok: false,
        message: "The scanning service could not be reached.",
      });
    } finally {
      busyRef.current = false;
      setBusy(false);
    }
  }

  async function startCamera() {
    if (cameraStarting || cameraActive) return;

    if (!navigator.mediaDevices?.getUserMedia) {
      setCameraError(
        "Camera access requires HTTPS or localhost and a supported browser.",
      );
      return;
    }

    setCameraError("");
    setResult(null);
    setCameraStarting(true);
    lastCameraPayloadRef.current = "";

    try {
      const reader = new BrowserMultiFormatReader();

      if (!videoRef.current) {
        throw new Error("Camera preview is unavailable.");
      }

      const controls = await reader.decodeFromConstraints(
        {
          audio: false,
          video: {
            facingMode: { ideal: "environment" },
          },
        },
        videoRef.current,
        (decoded) => {
          if (!decoded || busyRef.current) return;

          const payload = decoded.getText().trim();

          if (!payload || payload === lastCameraPayloadRef.current) {
            return;
          }

          lastCameraPayloadRef.current = payload;
          setQrPayload(payload);
          void submitPayload(payload);
        },
      );

      controlsRef.current = controls;
      setCameraActive(true);
    } catch (error) {
      const message =
        error instanceof Error ? error.message : "Camera could not start.";

      setCameraError(
        message.toLowerCase().includes("permission")
          ? "Camera permission was denied. Allow camera access in your browser settings and try again."
          : `Could not start the camera: ${message}`,
      );
    } finally {
      setCameraStarting(false);
    }
  }

  function stopCamera() {
    controlsRef.current?.stop();
    controlsRef.current = null;

    const stream = videoRef.current?.srcObject;

    if (stream instanceof MediaStream) {
      stream.getTracks().forEach((track) => track.stop());
    }

    if (videoRef.current) {
      videoRef.current.srcObject = null;
    }

    setCameraActive(false);
    setCameraStarting(false);
    lastCameraPayloadRef.current = "";
  }

  function handleManualScan(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    void submitPayload(qrPayload);
  }

  useEffect(() => {
    const videoElement = videoRef.current;

    return () => {
      controlsRef.current?.stop();

      const stream = videoElement?.srcObject;

      if (stream instanceof MediaStream) {
        stream.getTracks().forEach((track) => track.stop());
      }
    };
  }, []);

  if (assigned.length === 0) {
    return (
      <div className="empty-state">
        <h2>No door assignments</h2>
        <p>
          An organiser must assign your account as DoorStaff for an event
          before you can scan tickets.
        </p>
      </div>
    );
  }

  return (
    <section className="scanner-panel">
      <div className="scanner-heading">
        <div>
          <span className="scanner-eyebrow">GIGGATE GATE CONTROL</span>
          <h2>Verify a ticket</h2>
          <p>
            Scan a customer&apos;s ticket QR code to verify it and record entry.
          </p>
        </div>
        <span className="scanner-live-status">
          {cameraActive ? "Camera active" : "Ready"}
        </span>
      </div>

      <label className="form-field scanner-event-select">
        Event
        <select
          value={eventId}
          onChange={(event) => {
            setEventId(event.target.value);
            setResult(null);
            lastCameraPayloadRef.current = "";
          }}
          disabled={busy}
        >
          {assigned.map((item) => (
            <option key={item.eventId} value={item.eventId}>
              {item.name}
            </option>
          ))}
        </select>
      </label>

      <div className="camera-scanner">
        <video
          ref={videoRef}
          className="scanner-video"
          autoPlay
          muted
          playsInline
          aria-label="Live QR code camera preview"
        />

        {!cameraActive && !cameraStarting && (
          <div className="scanner-placeholder">
            <span className="scanner-placeholder-icon">⌗</span>
            <strong>Camera scanner is off</strong>
            <span>Start the camera and point it at a ticket QR code.</span>
          </div>
        )}

        {cameraStarting && (
          <div className="scanner-placeholder">
            <strong>Starting camera…</strong>
            <span>Please allow camera access when prompted.</span>
          </div>
        )}

        {cameraActive && (
          <div className="scanner-frame" aria-hidden="true">
            <span />
            <span />
            <span />
            <span />
          </div>
        )}
      </div>

      <div className="scanner-camera-actions">
        {!cameraActive ? (
          <button
            className="primary-button"
            type="button"
            onClick={startCamera}
            disabled={cameraStarting || busy || !eventId}
          >
            {cameraStarting ? "Starting camera…" : "Start QR scanner"}
          </button>
        ) : (
          <button
            className="secondary-button"
            type="button"
            onClick={stopCamera}
          >
            Stop camera
          </button>
        )}
      </div>

      {cameraError && (
        <p className="form-error" role="alert">
          {cameraError}
        </p>
      )}

      {result && (
        <div
          className={`scanner-result ${result.ok ? "scanner-result-success" : "scanner-result-error"}`}
          role="status"
          aria-live="polite"
        >
          <strong>{result.ok ? "Ticket accepted" : "Ticket rejected"}</strong>
          <span>{result.message}</span>
        </div>
      )}

      <details className="scanner-manual-entry">
        <summary>Enter ticket code manually</summary>
        <form className="scanner-form" onSubmit={handleManualScan}>
          <label className="form-field">
            Signed QR code
            <textarea
              value={qrPayload}
              onChange={(event) => setQrPayload(event.target.value)}
              rows={3}
              maxLength={1000}
              placeholder="Paste the signed ticket code here"
            />
          </label>

          <button
            className="primary-button"
            type="submit"
            disabled={busy || !eventId || !qrPayload.trim()}
          >
            {busy ? "Checking ticket…" : "Verify and admit"}
          </button>
        </form>
      </details>

      <p className="scanner-security-note">
        Every admission is verified by GigGate. A ticket can only be admitted
        once, including when multiple staff members scan it simultaneously.
      </p>
    </section>
  );
}
