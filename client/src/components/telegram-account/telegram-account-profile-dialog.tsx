import { useEffect, useMemo, useRef, type ChangeEvent } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useQueryClient } from "@tanstack/react-query";
import { Loader2, Trash2, Upload } from "lucide-react";
import { toast } from "sonner";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
} from "@/components/ui/dialog";
import {
    Form,
    FormControl,
    FormDescription,
    FormField,
    FormItem,
    FormLabel,
    FormMessage,
} from "@/components/ui/form";
import { Input } from "@/components/ui/input";
import {
    Select,
    SelectContent,
    SelectItem,
    SelectTrigger,
    SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useGetApiV1Schedule } from "@/api/endpoints/schedule/schedule";
import {
    getGetApiV1TelegramSessionIdProfileQueryKey,
    useDeleteApiV1TelegramSessionIdProfileAvatar,
    useGetApiV1TelegramSessionIdProfile,
    usePostApiV1TelegramSessionIdProfileAvatar,
    usePutApiV1TelegramSessionIdProfile,
} from "@/api/endpoints/telegram-session/telegram-session";
import type {
    TelegramProfileResponse,
    TelegramSessionResponse,
} from "@/api/endpoints/tgPosterAPI.schemas";

const NAME_MAX_LENGTH = 64;
const MAX_AVATAR_BYTES = 10 * 1024 * 1024;
const ALLOWED_AVATAR_TYPES = new Set(["image/jpeg", "image/png", "image/webp"]);
const NO_CHANNEL_VALUE = "__none__";

function createProfileSchema(bioMaxLength: number) {
    return z.object({
        firstName: z
            .string()
            .trim()
            .min(1, "Имя обязательно")
            .max(NAME_MAX_LENGTH, `Максимум ${NAME_MAX_LENGTH} символов`),
        lastName: z
            .string()
            .trim()
            .max(NAME_MAX_LENGTH, `Максимум ${NAME_MAX_LENGTH} символов`)
            .optional(),
        bio: z
            .string()
            .max(bioMaxLength, `Максимум ${bioMaxLength} символов`)
            .optional(),
        personalChannelId: z.string(),
    });
}

type ProfileFormValues = z.infer<ReturnType<typeof createProfileSchema>>;

function normalizeChannelMention(raw: string): string | null {
    const trimmed = raw.trim();
    if (!trimmed) {
        return null;
    }

    if (trimmed.startsWith("@")) {
        return trimmed;
    }

    const match = trimmed.match(/^(?:https?:\/\/)?t\.me\/([^/?#\s]+)/i);
    if (match?.[1]) {
        const segment = match[1];
        return segment.startsWith("+") ? `t.me/${segment}` : `@${segment}`;
    }

    if (trimmed.startsWith("-")) {
        return null;
    }

    return `@${trimmed}`;
}

interface ProfileFormContentProps {
    sessionId: string;
    profile: TelegramProfileResponse;
    onClose: () => void;
}

function ProfileFormContent({ sessionId, profile, onClose }: ProfileFormContentProps) {
    const queryClient = useQueryClient();
    const fileInputRef = useRef<HTMLInputElement>(null);
    const bioMaxLength = profile.bioMaxLength || 70;
    const formSchema = useMemo(() => createProfileSchema(bioMaxLength), [bioMaxLength]);

    const { data: schedulesData } = useGetApiV1Schedule();

    const scheduleChannels = useMemo(() => {
        const items = schedulesData?.items ?? [];
        const unique = new Map<string, string>();
        for (const schedule of items) {
            const mention = normalizeChannelMention(schedule.channelName);
            if (!mention) {
                continue;
            }
            const key = mention.toLowerCase();
            if (!unique.has(key)) {
                unique.set(key, mention);
            }
        }
        return Array.from(unique.values());
    }, [schedulesData?.items]);

    const form = useForm<ProfileFormValues>({
        resolver: zodResolver(formSchema),
        defaultValues: {
            firstName: profile.firstName ?? "",
            lastName: profile.lastName ?? "",
            bio: profile.bio ?? "",
            personalChannelId: profile.personalChannelId != null
                ? String(profile.personalChannelId)
                : NO_CHANNEL_VALUE,
        },
    });

    useEffect(() => {
        form.reset({
            firstName: profile.firstName ?? "",
            lastName: profile.lastName ?? "",
            bio: profile.bio ?? "",
            personalChannelId: profile.personalChannelId != null
                ? String(profile.personalChannelId)
                : NO_CHANNEL_VALUE,
        });
    }, [profile, form]);

    function setCachedProfile(updated: TelegramProfileResponse) {
        queryClient.setQueryData(getGetApiV1TelegramSessionIdProfileQueryKey(sessionId), updated);
    }

    const { mutate: updateProfile, isPending: isSaving } = usePutApiV1TelegramSessionIdProfile({
        mutation: {
            onSuccess: (updated) => {
                setCachedProfile(updated);
                toast.success("Профиль Telegram обновлён");
                onClose();
            },
            onError: (error) => {
                toast.error("Не удалось сохранить профиль", {
                    description: error.title || "Ошибка при обращении к Telegram",
                });
            },
        },
    });

    const { mutate: uploadAvatar, isPending: isUploadingAvatar } = usePostApiV1TelegramSessionIdProfileAvatar({
        mutation: {
            onSuccess: (updated) => {
                setCachedProfile(updated);
                toast.success("Аватарка обновлена");
            },
            onError: (error) => {
                toast.error("Не удалось загрузить аватарку", {
                    description: error.title || "Проверьте формат и размер изображения",
                });
            },
        },
    });

    const { mutate: deleteAvatar, isPending: isDeletingAvatar } = useDeleteApiV1TelegramSessionIdProfileAvatar({
        mutation: {
            onSuccess: (updated) => {
                setCachedProfile(updated);
                toast.success("Аватарка удалена");
            },
            onError: (error) => {
                toast.error("Не удалось удалить аватарку", {
                    description: error.title || "Ошибка при обращении к Telegram",
                });
            },
        },
    });

    const isAvatarBusy = isUploadingAvatar || isDeletingAvatar;
    const isBusy = isSaving || isAvatarBusy;
    const bioValue = form.watch("bio") ?? "";
    const firstNameValue = form.watch("firstName") ?? "";
    const avatarInitial = (firstNameValue.trim()[0] || profile.firstName[0] || "?").toUpperCase();

    function handleAvatarSelected(event: ChangeEvent<HTMLInputElement>) {
        const file = event.target.files?.[0];
        event.target.value = "";
        if (!file) {
            return;
        }

        if (!ALLOWED_AVATAR_TYPES.has(file.type)) {
            toast.error("Поддерживаются только изображения JPG, PNG и WebP");
            return;
        }

        if (file.size === 0 || file.size > MAX_AVATAR_BYTES) {
            toast.error("Размер изображения должен быть больше 0 и не превышать 10 МБ");
            return;
        }

        uploadAvatar({ id: sessionId, data: { File: file } });
    }

    function handleInsertChannel(mention: string) {
        const current = form.getValues("bio") ?? "";
        if (current.toLowerCase().includes(mention.toLowerCase())) {
            return;
        }

        const separator = current.trim().length === 0 ? "" : current.endsWith(" ") || current.endsWith("\n") ? "" : " ";
        const next = `${current}${separator}${mention}`;
        form.setValue("bio", next, { shouldDirty: true, shouldValidate: true });
    }

    function onSubmit(values: ProfileFormValues) {
        const personalChannelId = values.personalChannelId === NO_CHANNEL_VALUE
            ? null
            : Number(values.personalChannelId);

        updateProfile({
            id: sessionId,
            data: {
                firstName: values.firstName.trim(),
                lastName: values.lastName?.trim() || null,
                bio: values.bio?.trim() || null,
                personalChannelId,
            },
        });
    }

    return (
        <div className="space-y-5">
            <div className="flex items-center gap-4">
                <Avatar className="h-16 w-16">
                    {profile.avatarUrl && (
                        <AvatarImage src={profile.avatarUrl} alt="Аватарка профиля Telegram" />
                    )}
                    <AvatarFallback className="text-lg font-semibold">
                        {avatarInitial}
                    </AvatarFallback>
                </Avatar>

                <div className="flex flex-1 flex-col gap-2 min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                        <input
                            ref={fileInputRef}
                            type="file"
                            accept="image/jpeg,image/png,image/webp"
                            className="hidden"
                            onChange={handleAvatarSelected}
                        />
                        <Button
                            type="button"
                            variant="outline"
                            size="sm"
                            disabled={isBusy}
                            onClick={() => fileInputRef.current?.click()}
                        >
                            {isUploadingAvatar ? (
                                <>
                                    <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                                    Загрузка...
                                </>
                            ) : (
                                <>
                                    <Upload className="mr-2 h-4 w-4" />
                                    Загрузить фото
                                </>
                            )}
                        </Button>

                        {profile.hasAvatar && (
                            <Button
                                type="button"
                                variant="ghost"
                                size="sm"
                                className="text-destructive hover:text-destructive"
                                disabled={isBusy}
                                onClick={() => deleteAvatar({ id: sessionId })}
                            >
                                {isDeletingAvatar ? (
                                    <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                                ) : (
                                    <Trash2 className="mr-2 h-4 w-4" />
                                )}
                                Удалить фото
                            </Button>
                        )}
                    </div>
                    <p className="text-xs text-muted-foreground">
                        JPG, PNG или WebP, до 10 МБ
                        {profile.username ? ` · @${profile.username}` : ""}
                    </p>
                </div>
            </div>

            <Form {...form}>
                <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-4">
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                        <FormField
                            control={form.control}
                            name="firstName"
                            render={({ field }) => (
                                <FormItem>
                                    <FormLabel>Имя</FormLabel>
                                    <FormControl>
                                        <Input placeholder="Имя" maxLength={NAME_MAX_LENGTH} {...field} />
                                    </FormControl>
                                    <FormMessage />
                                </FormItem>
                            )}
                        />
                        <FormField
                            control={form.control}
                            name="lastName"
                            render={({ field }) => (
                                <FormItem>
                                    <FormLabel>Фамилия</FormLabel>
                                    <FormControl>
                                        <Input
                                            placeholder="Не указана"
                                            maxLength={NAME_MAX_LENGTH}
                                            {...field}
                                            value={field.value ?? ""}
                                        />
                                    </FormControl>
                                    <FormMessage />
                                </FormItem>
                            )}
                        />
                    </div>

                    <FormField
                        control={form.control}
                        name="bio"
                        render={({ field }) => (
                            <FormItem>
                                <div className="flex items-center justify-between gap-2">
                                    <FormLabel>О себе</FormLabel>
                                    <span
                                        className={`text-xs ${
                                            bioValue.length > bioMaxLength
                                                ? "text-destructive"
                                                : "text-muted-foreground"
                                        }`}
                                    >
                                        {bioValue.length} / {bioMaxLength}
                                    </span>
                                </div>
                                <FormControl>
                                    <Textarea
                                        placeholder="Короткое описание или ссылка на канал"
                                        rows={3}
                                        {...field}
                                        value={field.value ?? ""}
                                    />
                                </FormControl>
                                <FormDescription>
                                    Сюда можно вписать @username или ссылку t.me/+... на любой канал без прав владельца
                                </FormDescription>
                                {scheduleChannels.length > 0 && (
                                    <div className="pt-1 space-y-1.5">
                                        <p className="text-xs text-muted-foreground">
                                            Вставить канал из расписаний:
                                        </p>
                                        <div className="flex flex-wrap gap-1.5">
                                            {scheduleChannels.map((mention) => (
                                                <button
                                                    key={mention}
                                                    type="button"
                                                    onClick={() => handleInsertChannel(mention)}
                                                    className="focus:outline-none"
                                                >
                                                    <Badge
                                                        variant="secondary"
                                                        className="cursor-pointer hover:bg-secondary/80"
                                                    >
                                                        {mention}
                                                    </Badge>
                                                </button>
                                            ))}
                                        </div>
                                    </div>
                                )}
                                <FormMessage />
                            </FormItem>
                        )}
                    />

                    <FormField
                        control={form.control}
                        name="personalChannelId"
                        render={({ field }) => (
                            <FormItem>
                                <FormLabel>Личный канал (карточка в профиле)</FormLabel>
                                <Select
                                    onValueChange={field.onChange}
                                    value={field.value}
                                    disabled={profile.availablePersonalChannels.length === 0}
                                >
                                    <FormControl>
                                        <SelectTrigger>
                                            <SelectValue placeholder="Не выбран" />
                                        </SelectTrigger>
                                    </FormControl>
                                    <SelectContent>
                                        <SelectItem value={NO_CHANNEL_VALUE}>Не выбран</SelectItem>
                                        {profile.availablePersonalChannels.map((channel) => (
                                            <SelectItem key={channel.id} value={String(channel.id)}>
                                                {channel.title} (@{channel.username})
                                            </SelectItem>
                                        ))}
                                    </SelectContent>
                                </Select>
                                <FormDescription>
                                    {profile.availablePersonalChannels.length === 0
                                        ? "У аккаунта нет собственных публичных каналов. Telegram разрешает закреплять карточкой только публичные каналы, где аккаунт — владелец; ссылку на любой канал можно указать в поле «О себе»"
                                        : "Закрепляется нативной карточкой с превью последнего поста над разделом «О себе»"}
                                </FormDescription>
                                <FormMessage />
                            </FormItem>
                        )}
                    />

                    <DialogFooter>
                        <Button type="button" variant="outline" onClick={onClose} disabled={isBusy}>
                            Отмена
                        </Button>
                        <Button type="submit" disabled={isBusy}>
                            {isSaving ? (
                                <>
                                    <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                                    Сохранение...
                                </>
                            ) : (
                                "Сохранить"
                            )}
                        </Button>
                    </DialogFooter>
                </form>
            </Form>
        </div>
    );
}

interface ProfileDialogInnerProps {
    sessionId: string;
    accountName: string;
    onClose: () => void;
}

function ProfileDialogInner({ sessionId, accountName, onClose }: ProfileDialogInnerProps) {
    const {
        data: profile,
        isLoading,
        error,
        refetch,
    } = useGetApiV1TelegramSessionIdProfile(sessionId, {
        query: { retry: false, refetchOnWindowFocus: false },
    });

    return (
        <Dialog open onOpenChange={(open) => !open && onClose()}>
            <DialogContent className="sm:max-w-[540px]">
                <DialogHeader>
                    <DialogTitle>Профиль Telegram</DialogTitle>
                    <DialogDescription>
                        {accountName}
                        {profile?.isPremium ? " · Telegram Premium" : ""}
                    </DialogDescription>
                </DialogHeader>

                {isLoading ? (
                    <div className="flex items-center gap-2 py-8 text-sm text-muted-foreground">
                        <Loader2 className="h-4 w-4 animate-spin" />
                        Загружаем профиль из Telegram...
                    </div>
                ) : error ? (
                    <div className="space-y-4 py-2">
                        <p className="text-sm text-destructive">
                            {error.title || "Не удалось загрузить профиль Telegram"}
                        </p>
                        <DialogFooter>
                            <Button type="button" variant="outline" onClick={onClose}>
                                Закрыть
                            </Button>
                            <Button type="button" onClick={() => void refetch()}>
                                Повторить
                            </Button>
                        </DialogFooter>
                    </div>
                ) : profile ? (
                    <ProfileFormContent sessionId={sessionId} profile={profile} onClose={onClose} />
                ) : null}
            </DialogContent>
        </Dialog>
    );
}

interface TelegramAccountProfileDialogProps {
    account: TelegramSessionResponse | null;
    onClose: () => void;
}

export function TelegramAccountProfileDialog({ account, onClose }: TelegramAccountProfileDialogProps) {
    const sessionId = account?.id;
    if (account == null || sessionId == null) {
        return null;
    }

    return (
        <ProfileDialogInner
            key={sessionId}
            sessionId={sessionId}
            accountName={account.name || account.phoneNumber || "Аккаунт"}
            onClose={onClose}
        />
    );
}
