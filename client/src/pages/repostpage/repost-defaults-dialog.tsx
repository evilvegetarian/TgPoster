import {useForm} from "react-hook-form";
import {zodResolver} from "@hookform/resolvers/zod";
import {z} from "zod";
import {Loader2} from "lucide-react";
import {toast} from "sonner";
import {Button} from "@/components/ui/button";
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
import {Input} from "@/components/ui/input";
import {
    Select,
    SelectContent,
    SelectItem,
    SelectTrigger,
    SelectValue,
} from "@/components/ui/select";
import {usePutApiV1RepostSettingsId} from "@/api/endpoints/repost/repost.ts";
import {
    RepostPoolRepeatMode,
    RepostSourceMode,
    type RepostSettingsResponse,
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {
    REPOST_POOL_REPEAT_MODE_LABELS,
    REPOST_SOURCE_MODE_LABELS,
    RepostRandomnessFields,
    captionDropCheck,
    captionDropError,
    delayRangeCheck,
    delayRangeError,
    repostRandomnessShape,
} from "@/pages/repostpage/repost-randomness-fields.tsx";

const defaultsSchema = z.object({
    name: z.string().max(200, "Максимум 200 символов"),
    sourceMode: z.nativeEnum(RepostSourceMode),
    poolIntervalMinMinutes: z.coerce.number().int().min(1, "Минимум 1 минута").max(10080),
    poolIntervalMaxMinutes: z.coerce.number().int().min(1, "Минимум 1 минута").max(10080),
    poolRepeatMode: z.nativeEnum(RepostPoolRepeatMode),
    poolRepeatCooldownDays: z.coerce.number().int().min(1, "Минимум 1 день").max(365, "Максимум 365 дней"),
    activeHoursStart: z.string().min(4),
    activeHoursEnd: z.string().min(4),
    timeZoneId: z.string().min(1, "Укажите часовой пояс IANA").max(100),
    maxSessionPostsPerDay: z.coerce.number().int().min(1, "Минимум 1").nullable(),
    ...repostRandomnessShape,
})
    .refine(delayRangeCheck, delayRangeError)
    .refine(captionDropCheck, captionDropError)
    .refine((data) => data.poolIntervalMaxMinutes >= data.poolIntervalMinMinutes, {
        message: "Максимальная пауза не может быть меньше минимальной",
        path: ["poolIntervalMaxMinutes"],
    });

type FormValues = z.infer<typeof defaultsSchema>;

function toTimeInput(value: string): string {
    return value.slice(0, 5);
}

function toApiTime(value: string): string {
    return value.length === 5 ? `${value}:00` : value;
}

interface RepostDefaultsDialogProps {
    settings: RepostSettingsResponse;
    open: boolean;
    onOpenChange: (open: boolean) => void;
    onSuccess: () => void;
}

export function RepostDefaultsDialog({
    settings,
    open,
    onOpenChange,
    onSuccess,
}: RepostDefaultsDialogProps) {
    const hasSchedule = settings.scheduleId != null;

    const form = useForm<FormValues>({
        resolver: zodResolver(defaultsSchema),
        values: {
            name: settings.name,
            sourceMode: settings.sourceMode,
            poolIntervalMinMinutes: settings.poolIntervalMinMinutes,
            poolIntervalMaxMinutes: settings.poolIntervalMaxMinutes,
            poolRepeatMode: settings.poolRepeatMode ?? RepostPoolRepeatMode.CycleLeastRecent,
            poolRepeatCooldownDays: settings.poolRepeatCooldownDays ?? 7,
            activeHoursStart: toTimeInput(settings.activeHoursStart),
            activeHoursEnd: toTimeInput(settings.activeHoursEnd),
            timeZoneId: settings.timeZoneId,
            maxSessionPostsPerDay: settings.maxSessionPostsPerDay ?? null,
            delayMinSeconds: settings.defaultDelayMinSeconds,
            delayMaxSeconds: settings.defaultDelayMaxSeconds,
            repostEveryNth: settings.defaultRepostEveryNth,
            skipProbability: settings.defaultSkipProbability,
            maxRepostsPerDay: settings.defaultMaxRepostsPerDay,
            dropAuthor: settings.defaultDropAuthor,
            dropMediaCaptions: settings.defaultDropMediaCaptions,
            removeSignature: settings.defaultRemoveSignature,
            removeLinks: settings.defaultRemoveLinks,
            sourceModeOverride: settings.defaultSourceModeOverride ?? null,
        },
    });

    const {mutate: updateSettings, isPending} = usePutApiV1RepostSettingsId({
        mutation: {
            onSuccess: () => {
                toast.success("Настройки кампании сохранены");
                onOpenChange(false);
                onSuccess();
            },
            onError: (error) => {
                toast.error("Ошибка сохранения", {
                    description: error.title || "Не удалось сохранить настройки кампании",
                });
            },
        },
    });

    function onSubmit(values: FormValues) {
        updateSettings({
            id: settings.id,
            data: {
                isActive: settings.isActive,
                name: values.name.trim() || null,
                scheduleId: settings.scheduleId ?? null,
                sourceMode: hasSchedule ? values.sourceMode : RepostSourceMode.MediaPoolOnly,
                poolIntervalMinMinutes: values.poolIntervalMinMinutes,
                poolIntervalMaxMinutes: values.poolIntervalMaxMinutes,
                poolRepeatMode: values.poolRepeatMode,
                poolRepeatCooldownDays: values.poolRepeatCooldownDays,
                activeHoursStart: toApiTime(values.activeHoursStart),
                activeHoursEnd: toApiTime(values.activeHoursEnd),
                timeZoneId: values.timeZoneId.trim(),
                maxSessionPostsPerDay: values.maxSessionPostsPerDay,
                defaultDelayMinSeconds: values.delayMinSeconds,
                defaultDelayMaxSeconds: values.delayMaxSeconds,
                defaultRepostEveryNth: values.repostEveryNth,
                defaultSkipProbability: values.skipProbability,
                defaultMaxRepostsPerDay: values.maxRepostsPerDay,
                defaultDropAuthor: values.dropAuthor,
                defaultDropMediaCaptions: values.dropMediaCaptions,
                defaultRemoveSignature: values.removeSignature,
                defaultRemoveLinks: values.removeLinks,
                defaultSourceModeOverride: values.sourceModeOverride ?? undefined,
            },
        });
    }

    function handleOpenChange(isOpen: boolean) {
        if (!isOpen && !isPending) {
            form.reset();
        }
        onOpenChange(isOpen);
    }

    return (
        <Dialog open={open} onOpenChange={handleOpenChange}>
            <DialogContent className="sm:max-w-[560px] max-h-[90vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>Настройки кампании и значения по умолчанию</DialogTitle>
                    <DialogDescription>
                        Ритм пула медиа применяется ко всей кампании сразу, а параметры пересылки копируются на новые чаты
                    </DialogDescription>
                </DialogHeader>

                <Form {...form}>
                    <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-4">
                        <FormField
                            control={form.control}
                            name="name"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>Название кампании</FormLabel>
                                    <FormControl>
                                        <Input {...field} disabled={isPending}/>
                                    </FormControl>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <FormField
                            control={form.control}
                            name="sourceMode"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>Режим источника кампании</FormLabel>
                                    <Select
                                        value={hasSchedule ? field.value : RepostSourceMode.MediaPoolOnly}
                                        onValueChange={(value) => field.onChange(value as RepostSourceMode)}
                                        disabled={isPending || !hasSchedule}
                                    >
                                        <FormControl>
                                            <SelectTrigger>
                                                <SelectValue/>
                                            </SelectTrigger>
                                        </FormControl>
                                        <SelectContent>
                                            {hasSchedule && (
                                                <SelectItem value={RepostSourceMode.ScheduleOnly}>
                                                    {REPOST_SOURCE_MODE_LABELS.ScheduleOnly}
                                                </SelectItem>
                                            )}
                                            <SelectItem value={RepostSourceMode.MediaPoolOnly}>
                                                {REPOST_SOURCE_MODE_LABELS.MediaPoolOnly}
                                            </SelectItem>
                                            {hasSchedule && (
                                                <SelectItem value={RepostSourceMode.Mixed}>
                                                    {REPOST_SOURCE_MODE_LABELS.Mixed}
                                                </SelectItem>
                                            )}
                                        </SelectContent>
                                    </Select>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <div className="rounded-lg border p-3 space-y-3">
                            <p className="text-sm font-medium">Ритм раздачи из пула медиа</p>
                            <div className="grid grid-cols-2 gap-3">
                                <FormField
                                    control={form.control}
                                    name="poolIntervalMinMinutes"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Пауза от (мин)</FormLabel>
                                            <FormControl>
                                                <Input type="number" min={1} max={10080} {...field} disabled={isPending}/>
                                            </FormControl>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                                <FormField
                                    control={form.control}
                                    name="poolIntervalMaxMinutes"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Пауза до (мин)</FormLabel>
                                            <FormControl>
                                                <Input type="number" min={1} max={10080} {...field} disabled={isPending}/>
                                            </FormControl>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                                <FormField
                                    control={form.control}
                                    name="activeHoursStart"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Активен с</FormLabel>
                                            <FormControl>
                                                <Input type="time" {...field} disabled={isPending}/>
                                            </FormControl>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                                <FormField
                                    control={form.control}
                                    name="activeHoursEnd"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Активен до</FormLabel>
                                            <FormControl>
                                                <Input type="time" {...field} disabled={isPending}/>
                                            </FormControl>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                            </div>
                            <div className="grid grid-cols-2 gap-3">
                                <FormField
                                    control={form.control}
                                    name="timeZoneId"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Часовой пояс (IANA)</FormLabel>
                                            <FormControl>
                                                <Input placeholder="Europe/Moscow" {...field} disabled={isPending}/>
                                            </FormControl>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                                <FormField
                                    control={form.control}
                                    name="maxSessionPostsPerDay"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Лимит кампании в день</FormLabel>
                                            <FormControl>
                                                <Input
                                                    type="number"
                                                    min={1}
                                                    placeholder="Без лимита"
                                                    value={field.value ?? ""}
                                                    onChange={(e) => {
                                                        const val = e.target.value;
                                                        field.onChange(val === "" ? null : Number(val));
                                                    }}
                                                    disabled={isPending}
                                                />
                                            </FormControl>
                                            <FormDescription>Общий потолок отправок</FormDescription>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                            </div>
                            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                                <FormField
                                    control={form.control}
                                    name="poolRepeatMode"
                                    render={({field}) => (
                                        <FormItem>
                                            <FormLabel>Повторы креативов из пула</FormLabel>
                                            <Select
                                                value={field.value}
                                                onValueChange={(value) => field.onChange(value as RepostPoolRepeatMode)}
                                                disabled={isPending}
                                            >
                                                <FormControl>
                                                    <SelectTrigger>
                                                        <SelectValue/>
                                                    </SelectTrigger>
                                                </FormControl>
                                                <SelectContent>
                                                    {(Object.values(RepostPoolRepeatMode) as RepostPoolRepeatMode[]).map((mode) => (
                                                        <SelectItem key={mode} value={mode}>
                                                            {REPOST_POOL_REPEAT_MODE_LABELS[mode]}
                                                        </SelectItem>
                                                    ))}
                                                </SelectContent>
                                            </Select>
                                            <FormMessage/>
                                        </FormItem>
                                    )}
                                />
                                {form.watch("poolRepeatMode") === RepostPoolRepeatMode.CooldownDays && (
                                    <FormField
                                        control={form.control}
                                        name="poolRepeatCooldownDays"
                                        render={({field}) => (
                                            <FormItem>
                                                <FormLabel>Повтор не ранее чем через, дней</FormLabel>
                                                <FormControl>
                                                    <Input type="number" min={1} max={365} {...field} disabled={isPending}/>
                                                </FormControl>
                                                <FormMessage/>
                                            </FormItem>
                                        )}
                                    />
                                )}
                            </div>
                        </div>

                        <p className="text-sm font-medium pt-1">Значения по умолчанию для новых чатов</p>
                        <RepostRandomnessFields form={form} disabled={isPending}/>

                        <DialogFooter>
                            <Button
                                type="button"
                                variant="outline"
                                onClick={() => handleOpenChange(false)}
                                disabled={isPending}
                            >
                                Отмена
                            </Button>
                            <Button type="submit" disabled={isPending}>
                                {isPending ? (
                                    <>
                                        <Loader2 className="mr-2 h-4 w-4 animate-spin"/>
                                        Сохранение...
                                    </>
                                ) : (
                                    "Сохранить"
                                )}
                            </Button>
                        </DialogFooter>
                    </form>
                </Form>
            </DialogContent>
        </Dialog>
    );
}
