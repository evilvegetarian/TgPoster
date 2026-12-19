import type {ComponentType} from "react"
import {
    CalendarDays,
    Home,
    MessageSquareText,
    Plug,
    Radio,
    Repeat2,
    Telescope,
} from "lucide-react"

export interface NavItem {
    title: string
    path: string
    icon: ComponentType<{className?: string}>
    exact?: boolean
    matchPrefixes?: ReadonlyArray<string>
}

export interface NavGroup {
    label: string
    items: ReadonlyArray<NavItem>
}

export const NAV_GROUPS: ReadonlyArray<NavGroup> = [
    {
        label: "Рабочее",
        items: [
            {
                title: "Главная",
                path: "/",
                icon: Home,
                exact: true,
            },
            {
                title: "Посты",
                path: "/messages",
                icon: MessageSquareText,
                matchPrefixes: ["/messages"],
            },
            {
                title: "Расписания",
                path: "/schedule",
                icon: CalendarDays,
                matchPrefixes: ["/schedule"],
            },
        ],
    },
    {
        label: "Источники и поиск",
        items: [
            {
                title: "Парсинг",
                path: "/parse-channel",
                icon: Radio,
                matchPrefixes: ["/parse-channel"],
            },
            {
                title: "Discover",
                path: "/discover",
                icon: Telescope,
                matchPrefixes: ["/discover"],
            },
        ],
    },
    {
        label: "Продвижение",
        items: [
            {
                title: "Репосты",
                path: "/repost-settings",
                icon: Repeat2,
                matchPrefixes: ["/repost-settings", "/repost-logs", "/comment-repost"],
            },
        ],
    },
    {
        label: "Инфраструктура",
        items: [
            {
                title: "Подключения",
                path: "/connections",
                icon: Plug,
                matchPrefixes: ["/connections"],
            },
        ],
    },
]

export function isNavItemActive(item: NavItem, pathname: string): boolean {
    if (item.exact) {
        return pathname === item.path
    }
    if (item.matchPrefixes) {
        return item.matchPrefixes.some(
            (prefix) => pathname === prefix || pathname.startsWith(`${prefix}/`),
        )
    }
    return pathname === item.path || pathname.startsWith(`${item.path}/`)
}

export function getRouteTitle(pathname: string): string {
    for (const group of NAV_GROUPS) {
        for (const item of group.items) {
            if (isNavItemActive(item, pathname)) {
                return item.title
            }
        }
    }
    return "TgPoster"
}
