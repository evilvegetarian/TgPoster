export interface TimeZoneRegion {
    code: "ru" | "eu" | "am" | "as";
    title: string;
}

export interface TimeZonePreset {
    ianaId: string;
    city: string;
    regionCode: TimeZoneRegion["code"];
}

export const TIME_ZONE_REGIONS: TimeZoneRegion[] = [
    {code: "ru", title: "Россия"},
    {code: "eu", title: "Европа"},
    {code: "am", title: "Америка"},
    {code: "as", title: "Азия / СНГ"},
];

export const TIME_ZONE_PRESETS: TimeZonePreset[] = [
    {ianaId: "Europe/Kaliningrad", city: "Калининград", regionCode: "ru"},
    {ianaId: "Europe/Moscow", city: "Москва", regionCode: "ru"},
    {ianaId: "Europe/Samara", city: "Самара", regionCode: "ru"},
    {ianaId: "Asia/Yekaterinburg", city: "Екатеринбург", regionCode: "ru"},
    {ianaId: "Asia/Omsk", city: "Омск", regionCode: "ru"},
    {ianaId: "Asia/Krasnoyarsk", city: "Красноярск", regionCode: "ru"},
    {ianaId: "Asia/Novosibirsk", city: "Новосибирск", regionCode: "ru"},
    {ianaId: "Asia/Irkutsk", city: "Иркутск", regionCode: "ru"},
    {ianaId: "Asia/Yakutsk", city: "Якутск", regionCode: "ru"},
    {ianaId: "Asia/Vladivostok", city: "Владивосток", regionCode: "ru"},
    {ianaId: "Asia/Magadan", city: "Магадан", regionCode: "ru"},
    {ianaId: "Asia/Kamchatka", city: "Камчатка", regionCode: "ru"},

    {ianaId: "Europe/London", city: "Лондон", regionCode: "eu"},
    {ianaId: "Europe/Berlin", city: "Берлин", regionCode: "eu"},
    {ianaId: "Europe/Warsaw", city: "Варшава", regionCode: "eu"},
    {ianaId: "Europe/Paris", city: "Париж", regionCode: "eu"},
    {ianaId: "Europe/Madrid", city: "Мадрид", regionCode: "eu"},
    {ianaId: "Europe/Kyiv", city: "Киев", regionCode: "eu"},
    {ianaId: "Europe/Istanbul", city: "Стамбул", regionCode: "eu"},
    {ianaId: "Europe/Minsk", city: "Минск", regionCode: "eu"},

    {ianaId: "America/New_York", city: "Нью-Йорк", regionCode: "am"},
    {ianaId: "America/Chicago", city: "Чикаго", regionCode: "am"},
    {ianaId: "America/Denver", city: "Денвер", regionCode: "am"},
    {ianaId: "America/Los_Angeles", city: "Лос-Анджелес", regionCode: "am"},
    {ianaId: "America/Toronto", city: "Торонто", regionCode: "am"},
    {ianaId: "America/Mexico_City", city: "Мехико", regionCode: "am"},
    {ianaId: "America/Sao_Paulo", city: "Сан-Паулу", regionCode: "am"},
    {ianaId: "America/Argentina/Buenos_Aires", city: "Буэнос-Айрес", regionCode: "am"},

    {ianaId: "Asia/Almaty", city: "Алматы", regionCode: "as"},
    {ianaId: "Asia/Tashkent", city: "Ташкент", regionCode: "as"},
    {ianaId: "Asia/Tbilisi", city: "Тбилиси", regionCode: "as"},
    {ianaId: "Asia/Yerevan", city: "Ереван", regionCode: "as"},
    {ianaId: "Asia/Baku", city: "Баку", regionCode: "as"},
    {ianaId: "Asia/Dubai", city: "Дубай", regionCode: "as"},
    {ianaId: "Asia/Bangkok", city: "Бангкок", regionCode: "as"},
    {ianaId: "Asia/Singapore", city: "Сингапур", regionCode: "as"},
    {ianaId: "Asia/Tokyo", city: "Токио", regionCode: "as"},
    {ianaId: "Asia/Seoul", city: "Сеул", regionCode: "as"},
];

const PRESET_BY_IANA = new Map<string, TimeZonePreset>(
    TIME_ZONE_PRESETS.map((preset) => [preset.ianaId, preset]),
);

export function isValidTimeZone(timeZoneId: string): boolean {
    try {
        new Intl.DateTimeFormat("en-US", {timeZone: timeZoneId});
        return true;
    } catch {
        return false;
    }
}

export function getBrowserTimeZone(): string {
    try {
        const tz = Intl.DateTimeFormat().resolvedOptions().timeZone;
        if (!tz) return "UTC";
        const normalized = tz === "Europe/Kiev" ? "Europe/Kyiv" : tz;
        return isValidTimeZone(normalized) ? normalized : "UTC";
    } catch {
        return "UTC";
    }
}

export function getTimeZoneParts(date: Date, timeZone: string): {
    year: number;
    month: number;
    day: number;
    hour: number;
    minute: number;
    second: number;
} {
    const formatter = new Intl.DateTimeFormat("en-US", {
        timeZone,
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit",
        second: "2-digit",
        hourCycle: "h23",
    });

    const parts = formatter.formatToParts(date);
    const get = (type: Intl.DateTimeFormatPartTypes) =>
        Number(parts.find((p) => p.type === type)?.value ?? "0");

    return {
        year: get("year"),
        month: get("month"),
        day: get("day"),
        hour: get("hour") === 24 ? 0 : get("hour"),
        minute: get("minute"),
        second: get("second"),
    };
}

export function getTimeZoneOffsetMinutes(timeZoneId: string, date: Date = new Date()): number {
    const tz = isValidTimeZone(timeZoneId) ? timeZoneId : "UTC";
    if (tz === "UTC") return 0;

    const local = getTimeZoneParts(date, tz);
    const utc = getTimeZoneParts(date, "UTC");
    const localMs = Date.UTC(local.year, local.month - 1, local.day, local.hour, local.minute, local.second);
    const utcMs = Date.UTC(utc.year, utc.month - 1, utc.day, utc.hour, utc.minute, utc.second);
    return Math.round((localMs - utcMs) / 60000);
}

export function formatTimeZoneOffset(timeZoneId: string, date: Date = new Date()): string {
    const offsetMinutes = getTimeZoneOffsetMinutes(timeZoneId, date);
    if (offsetMinutes === 0) return "UTC";

    const sign = offsetMinutes > 0 ? "+" : "-";
    const abs = Math.abs(offsetMinutes);
    const hours = Math.floor(abs / 60);
    const minutes = abs % 60;
    return minutes === 0
        ? `UTC${sign}${hours}`
        : `UTC${sign}${hours}:${minutes.toString().padStart(2, "0")}`;
}

export function formatTimeZoneLabel(timeZoneId?: string | null, date: Date = new Date()): string {
    if (!timeZoneId || timeZoneId === "UTC") return "UTC";
    const tz = isValidTimeZone(timeZoneId) ? timeZoneId : "UTC";
    if (tz === "UTC") return "UTC";

    const offsetLabel = formatTimeZoneOffset(tz, date);
    const preset = PRESET_BY_IANA.get(tz);
    return preset ? `${preset.city} (${offsetLabel})` : `${tz} (${offsetLabel})`;
}

export function isPresetTimeZone(timeZoneId?: string | null): boolean {
    if (!timeZoneId || timeZoneId === "UTC") return true;
    return PRESET_BY_IANA.has(timeZoneId);
}
