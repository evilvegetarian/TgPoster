import {format} from "date-fns";
import {ru} from "date-fns/locale";
import {getTimeZoneOffsetMinutes, getTimeZoneParts, isValidTimeZone} from "@/utils/timezones.ts";

function resolveSafeTimeZone(timeZone?: string | null): string | undefined {
    if (!timeZone) return undefined;
    return isValidTimeZone(timeZone) ? timeZone : "UTC";
}

function pad2(n: number): string {
    return n.toString().padStart(2, "0");
}

function resolveUtcFromLocalParts(
    year: number,
    month: number,
    day: number,
    hour: number,
    minute: number,
    second: number,
    timeZone: string,
): Date {
    const naiveUtcMs = Date.UTC(year, month - 1, day, hour, minute, second);
    let candidate = new Date(naiveUtcMs - getTimeZoneOffsetMinutes(timeZone, new Date(naiveUtcMs)) * 60000);
    candidate = new Date(naiveUtcMs - getTimeZoneOffsetMinutes(timeZone, candidate) * 60000);
    return candidate;
}

export function convertLocalToIsoTime(time: string, timeZone?: string | null) {
    const timeParts = time.split(":");
    if (timeParts.length < 2) {
        console.error(`Неверный формат времени: ${time}`);
        return time;
    }

    const hours = parseInt(timeParts[0], 10);
    const minutes = parseInt(timeParts[1], 10);
    const seconds = parseInt(timeParts[2] || "0", 10);

    if (isNaN(hours) || isNaN(minutes) || isNaN(seconds)) {
        console.error(`Неверные компоненты времени в: ${time}`);
        return time;
    }

    const safeTz = resolveSafeTimeZone(timeZone);
    if (safeTz) {
        const nowParts = getTimeZoneParts(new Date(), safeTz);
        const utcDate = resolveUtcFromLocalParts(
            nowParts.year,
            nowParts.month,
            nowParts.day,
            hours,
            minutes,
            seconds,
            safeTz,
        );
        return utcDate.toLocaleTimeString("ru", {timeStyle: "short", hour12: false, timeZone: "UTC"});
    }

    const date = new Date();
    date.setHours(hours, minutes, seconds, 0);
    return new Date(date).toLocaleTimeString("ru", {timeStyle: "short", hour12: false, timeZone: "UTC"});
}

export function convertUtcTimeToLocalTime(utcTimeString: string, timeZone?: string | null): string {
    if (!utcTimeString || typeof utcTimeString !== "string") {
        return "Invalid Time";
    }

    const timeParts = utcTimeString.split(":");
    if (timeParts.length < 2) {
        console.error(`Неверный формат времени: ${utcTimeString}`);
        return utcTimeString;
    }

    const hours = parseInt(timeParts[0], 10);
    const minutes = parseInt(timeParts[1], 10);
    const seconds = parseInt(timeParts[2] || "0", 10);

    if (isNaN(hours) || isNaN(minutes) || isNaN(seconds)) {
        console.error(`Неверные компоненты времени в: ${utcTimeString}`);
        return utcTimeString;
    }

    const date = new Date();
    date.setUTCHours(hours, minutes, seconds, 0);

    const safeTz = resolveSafeTimeZone(timeZone);
    if (safeTz) {
        return date.toLocaleTimeString("ru-RU", {
            hour: "2-digit",
            minute: "2-digit",
            hour12: false,
            timeZone: safeTz,
        });
    }

    return date.toLocaleTimeString();
}

export function utcToLocalString(utcString: string, timeZone?: string | null): string {
    const date = new Date(utcString);
    const safeTz = resolveSafeTimeZone(timeZone);
    if (!safeTz) {
        return format(date, "yyyy-MM-dd'T'HH:mm");
    }

    const p = getTimeZoneParts(date, safeTz);
    return `${p.year}-${pad2(p.month)}-${pad2(p.day)}T${pad2(p.hour)}:${pad2(p.minute)}`;
}

export function utcToShortLocalString(utcString: string, timeZone?: string | null): string {
    const date = new Date(utcString);
    const safeTz = resolveSafeTimeZone(timeZone);
    if (!safeTz) {
        return format(date, "dd MMM HH:mm", {locale: ru});
    }

    return new Intl.DateTimeFormat("ru-RU", {
        day: "2-digit",
        month: "short",
        hour: "2-digit",
        minute: "2-digit",
        hour12: false,
        timeZone: safeTz,
    }).format(date);
}

export function formatDateTimeInTimeZone(utcString: string, timeZone?: string | null): string {
    const date = new Date(utcString);
    const safeTz = resolveSafeTimeZone(timeZone);
    if (!safeTz) {
        return format(date, "dd.MM.yyyy HH:mm", {locale: ru});
    }

    const p = getTimeZoneParts(date, safeTz);
    return `${pad2(p.day)}.${pad2(p.month)}.${p.year} ${pad2(p.hour)}:${pad2(p.minute)}`;
}

export function localDateTimeToUtcIso(localDateTime: string, timeZone?: string | null): string {
    const safeTz = resolveSafeTimeZone(timeZone);
    if (!safeTz) {
        return new Date(localDateTime).toISOString();
    }

    const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?$/.exec(localDateTime.trim());
    if (!match) {
        return new Date(localDateTime).toISOString();
    }

    const utcDate = resolveUtcFromLocalParts(
        Number(match[1]),
        Number(match[2]),
        Number(match[3]),
        Number(match[4]),
        Number(match[5]),
        Number(match[6] ?? "0"),
        safeTz,
    );
    return utcDate.toISOString();
}
