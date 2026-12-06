import type {ScheduleReactionMode} from "@/api/endpoints/tgPosterAPI.schemas.ts"

export const POPULAR_TELEGRAM_REACTIONS: readonly string[] = [
    "👍", "❤", "🔥", "🥰", "👏", "😁", "🎉", "🤩",
    "😱", "🤯", "💯", "🤣", "⚡", "🏆", "🙏", "👌",
]

export const OTHER_TELEGRAM_REACTIONS: readonly string[] = [
    "👎", "🤔", "🤬", "😢", "🤮", "💩", "🕊", "🤡",
    "🥱", "🥴", "😍", "🐳", "❤‍🔥", "🌚", "🌭", "🍌",
    "💔", "🤨", "😐", "🍓", "🍾", "💋", "🖕", "😈",
    "😴", "😭", "🤓", "👻", "👨‍💻", "👀", "🎃", "🙈",
    "😇", "😨", "🤝", "✍", "🤗", "🫡", "🎅", "🎄",
    "☃", "💅", "🤪", "🗿", "🆒", "💘", "🙉", "🦄",
    "😘", "💊", "🙊", "😎", "👾", "🤷‍♂", "🤷", "🤷‍♀",
    "😡",
]

const DISPLAY_MAP: Record<string, string> = {
    "❤": "❤️",
    "🕊": "🕊️",
    "❤‍🔥": "❤️‍🔥",
    "⚡": "⚡️",
    "✍": "✍️",
    "☃": "☃️",
    "🤷‍♂": "🤷‍♂️",
    "🤷‍♀": "🤷‍♀️",
}

export function formatReactionDisplay(emoji: string): string {
    return DISPLAY_MAP[emoji] ?? emoji
}

export function formatScheduleReactionSummary(
    mode: ScheduleReactionMode,
    emojis?: readonly string[] | null,
): string | null {
    if (mode === "Off") {
        return null
    }

    if (mode === "Random") {
        return "Случайная из всех"
    }

    const list = emojis ?? []
    if (list.length === 0) {
        return "Не выбраны"
    }

    const displayed = list.slice(0, 5).map(formatReactionDisplay).join(" ")
    return list.length > 5 ? `${displayed} +${list.length - 5}` : displayed
}
