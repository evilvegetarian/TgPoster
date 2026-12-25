import {
    BotMemberStatus,
    BotRepostPoolAccess,
    BotScheduleRolePreset,
} from "@/api/endpoints/tgPosterAPI.schemas.ts";

export interface SchedulePermissionsFlags {
    canAddPosts: boolean;
    requireModeration: boolean;
    canEditPostContent: boolean;
    canEditPostTime: boolean;
    canDeletePosts: boolean;
    canApprovePosts: boolean;
    canPublishNow: boolean;
    canManageScheduleGrid: boolean;
    canManageChannelSettings: boolean;
}

export type SchedulePermissionFlagKey = keyof SchedulePermissionsFlags;

export interface PermissionFlagMeta {
    key: SchedulePermissionFlagKey;
    label: string;
    description: string;
    group: "add" | "posts" | "schedule";
}

export const PERMISSION_FLAGS: ReadonlyArray<PermissionFlagMeta> = [
    {
        key: "canAddPosts",
        label: "Добавлять новые посты",
        description: "Присылать посты и альбомы в очередь канала",
        group: "add",
    },
    {
        key: "requireModeration",
        label: "Отправлять посты только на модерацию",
        description: "Новые посты участника не выходят до одобрения",
        group: "add",
    },
    {
        key: "canEditPostContent",
        label: "Редактировать текст и медиа постов",
        description: "Менять или очищать текст и вложения постов в очереди",
        group: "posts",
    },
    {
        key: "canEditPostTime",
        label: "Менять время постов и порядок очереди",
        description: "Изменять время поста, пересчитывать и перемешивать очередь",
        group: "posts",
    },
    {
        key: "canDeletePosts",
        label: "Удалять посты из очереди",
        description: "Удалять запланированные, ошибочные посты и посты на модерации",
        group: "posts",
    },
    {
        key: "canApprovePosts",
        label: "Одобрять посты на модерации",
        description: "Подтверждать посты во вкладке «На модерации»",
        group: "posts",
    },
    {
        key: "canPublishNow",
        label: "Публиковать сейчас (вне расписания)",
        description: "Отправлять пост в канал немедленно",
        group: "posts",
    },
    {
        key: "canManageScheduleGrid",
        label: "Менять сетку расписания",
        description: "Настраивать дни, слоты времени, часовой пояс и случайный сдвиг",
        group: "schedule",
    },
    {
        key: "canManageChannelSettings",
        label: "Менять настройки и статус канала",
        description: "Ставить канал на паузу/включать, менять подпись и реакции",
        group: "schedule",
    },
];

export const PERMISSION_GROUPS: ReadonlyArray<{ id: PermissionFlagMeta["group"]; title: string }> = [
    {id: "add", title: "Добавление постов"},
    {id: "posts", title: "Очередь и редактирование постов"},
    {id: "schedule", title: "Расписание и настройки канала"},
];

export const ROLE_PRESET_FLAGS: Record<Exclude<BotScheduleRolePreset, "Custom">, SchedulePermissionsFlags> = {
    Viewer: {
        canAddPosts: false,
        requireModeration: false,
        canEditPostContent: false,
        canEditPostTime: false,
        canDeletePosts: false,
        canApprovePosts: false,
        canPublishNow: false,
        canManageScheduleGrid: false,
        canManageChannelSettings: false,
    },
    Contributor: {
        canAddPosts: true,
        requireModeration: true,
        canEditPostContent: false,
        canEditPostTime: false,
        canDeletePosts: false,
        canApprovePosts: false,
        canPublishNow: false,
        canManageScheduleGrid: false,
        canManageChannelSettings: false,
    },
    Author: {
        canAddPosts: true,
        requireModeration: false,
        canEditPostContent: false,
        canEditPostTime: false,
        canDeletePosts: false,
        canApprovePosts: false,
        canPublishNow: false,
        canManageScheduleGrid: false,
        canManageChannelSettings: false,
    },
    Editor: {
        canAddPosts: true,
        requireModeration: false,
        canEditPostContent: true,
        canEditPostTime: true,
        canDeletePosts: true,
        canApprovePosts: true,
        canPublishNow: false,
        canManageScheduleGrid: false,
        canManageChannelSettings: false,
    },
    Manager: {
        canAddPosts: true,
        requireModeration: false,
        canEditPostContent: true,
        canEditPostTime: true,
        canDeletePosts: true,
        canApprovePosts: true,
        canPublishNow: true,
        canManageScheduleGrid: true,
        canManageChannelSettings: true,
    },
};

export const ROLE_PRESET_OPTIONS: ReadonlyArray<{
    value: Exclude<BotScheduleRolePreset, "Custom">;
    label: string;
}> = [
    {value: BotScheduleRolePreset.Viewer, label: "Только просмотр"},
    {value: BotScheduleRolePreset.Contributor, label: "Автор (на модерацию)"},
    {value: BotScheduleRolePreset.Author, label: "Автор (в очередь)"},
    {value: BotScheduleRolePreset.Editor, label: "Редактор постов"},
    {value: BotScheduleRolePreset.Manager, label: "Полный доступ"},
];

export const ROLE_PRESET_LABELS: Record<BotScheduleRolePreset, string> = {
    Viewer: "Только просмотр",
    Contributor: "На модерацию",
    Author: "Автор",
    Editor: "Редактор",
    Manager: "Полный доступ",
    Custom: "Свои права",
};

export const REPOST_POOL_ACCESS_OPTIONS: ReadonlyArray<{
    value: BotRepostPoolAccess;
    label: string;
    description: string;
}> = [
    {
        value: BotRepostPoolAccess.None,
        label: "Нет доступа",
        description: "Раздел «Посев» полностью скрыт в боте",
    },
    {
        value: BotRepostPoolAccess.View,
        label: "Только просмотр",
        description: "Просмотр кампаний и медиатеки без изменений",
    },
    {
        value: BotRepostPoolAccess.Contribute,
        label: "Добавление креативов",
        description: "Просмотр и загрузка медиа и вариантов подписи в пул",
    },
    {
        value: BotRepostPoolAccess.Manage,
        label: "Полное управление",
        description: "Пауза кампаний, режим повторов, удаление и сброс креативов",
    },
];

export const REPOST_POOL_ACCESS_LABELS: Record<BotRepostPoolAccess, string> = {
    None: "Нет доступа",
    View: "Просмотр",
    Contribute: "Добавление медиа",
    Manage: "Полное управление",
};

export const MEMBER_STATUS_META: Record<
    BotMemberStatus,
    { label: string; variant: "default" | "secondary" | "destructive" | "outline" }
> = {
    Active: {label: "Активен", variant: "default"},
    Suspended: {label: "Доступ приостановлен", variant: "destructive"},
    PendingInvite: {label: "Ожидает перехода", variant: "secondary"},
    InviteExpired: {label: "Ссылка истекла", variant: "outline"},
};

export function normalizePermissions(flags: SchedulePermissionsFlags): SchedulePermissionsFlags {
    if (!flags.canAddPosts && flags.requireModeration) {
        return {...flags, requireModeration: false};
    }
    return flags;
}

export function detectPreset(flags: SchedulePermissionsFlags): BotScheduleRolePreset {
    const normalized = normalizePermissions(flags);
    for (const option of ROLE_PRESET_OPTIONS) {
        const presetFlags = ROLE_PRESET_FLAGS[option.value];
        const matches = PERMISSION_FLAGS.every((meta) => normalized[meta.key] === presetFlags[meta.key]);
        if (matches) {
            return option.value;
        }
    }
    return BotScheduleRolePreset.Custom;
}
