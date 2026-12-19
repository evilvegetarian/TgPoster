import {useState} from "react";
import {Link} from "react-router-dom";
import {Badge} from "@/components/ui/badge";
import {Button} from "@/components/ui/button";
import {Card, CardContent, CardHeader, CardTitle, CardDescription} from "@/components/ui/card";
import {Switch} from "@/components/ui/switch";
import {Images, Loader2, Plus, ScrollText, Settings, X} from "lucide-react";
import {toast} from "sonner";
import {AddDestinationDialog} from "@/pages/repostpage/add-destination-dialog.tsx";
import {ConfirmActionDialog} from "@/pages/repostpage/confirm-action-dialog.tsx";
import {RepostDefaultsDialog} from "@/pages/repostpage/repost-defaults-dialog.tsx";
import {RepostDestinationsList} from "@/pages/repostpage/repost-destinations-list.tsx";
import {RepostPromoPoolDialog} from "@/pages/repostpage/repost-promo-pool-dialog.tsx";
import {REPOST_SOURCE_MODE_LABELS} from "@/pages/repostpage/repost-randomness-fields.tsx";
import {
    useGetApiV1RepostSettingsId,
    useDeleteApiV1RepostSettingsId,
    usePutApiV1RepostSettingsId,
    getGetApiV1RepostSettingsQueryKey,
} from "@/api/endpoints/repost/repost.ts";
import type {RepostSettingsItemDto} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {useQueryClient} from "@tanstack/react-query";

interface RepostSettingsCardProps {
    settings: RepostSettingsItemDto;
}

export function RepostSettingsCard({settings}: RepostSettingsCardProps) {
    const [isAddDialogOpen, setIsAddDialogOpen] = useState(false);
    const [isDefaultsDialogOpen, setIsDefaultsDialogOpen] = useState(false);
    const [isPromoPoolOpen, setIsPromoPoolOpen] = useState(false);
    const [isDeleteOpen, setIsDeleteOpen] = useState(false);
    const queryClient = useQueryClient();

    const {data: detailedSettings, isLoading, refetch: refetchDetails} = useGetApiV1RepostSettingsId(
        settings.id
    );

    const {mutate: deleteSettings, isPending: isDeletingSettings} = useDeleteApiV1RepostSettingsId({
        mutation: {
            onSuccess: () => {
                toast.success("Настройки удалены", {
                    description: "Настройки репоста успешно удалены",
                });
                setIsDeleteOpen(false);
                refreshList();
            },
            onError: (error) => {
                toast.error("Ошибка удаления", {
                    description: error.title || "Не удалось удалить настройки репоста",
                });
            },
        },
    });

    const {mutate: updateSettings, isPending: isUpdatingSettings} = usePutApiV1RepostSettingsId({
        mutation: {
            onSuccess: (_, variables) => {
                toast.success(variables.data.isActive ? "Репост включён" : "Репост выключен");
                handleChanged();
            },
            onError: (error) => {
                toast.error("Ошибка обновления", {
                    description: error.title || "Не удалось изменить статус репоста",
                });
            },
        },
    });

    function refreshList() {
        void queryClient.invalidateQueries({queryKey: getGetApiV1RepostSettingsQueryKey()});
    }

    function handleChanged() {
        void refetchDetails();
        refreshList();
    }

    function handleToggleSettings(isActive: boolean) {
        if (!detailedSettings) return;

        updateSettings({
            id: settings.id,
            data: {
                isActive,
                name: detailedSettings.name,
                scheduleId: detailedSettings.scheduleId ?? null,
                sourceMode: detailedSettings.sourceMode,
                poolIntervalMinMinutes: detailedSettings.poolIntervalMinMinutes,
                poolIntervalMaxMinutes: detailedSettings.poolIntervalMaxMinutes,
                poolRepeatMode: detailedSettings.poolRepeatMode,
                poolRepeatCooldownDays: detailedSettings.poolRepeatCooldownDays,
                activeHoursStart: detailedSettings.activeHoursStart,
                activeHoursEnd: detailedSettings.activeHoursEnd,
                timeZoneId: detailedSettings.timeZoneId,
                maxSessionPostsPerDay: detailedSettings.maxSessionPostsPerDay ?? null,
                defaultDelayMinSeconds: detailedSettings.defaultDelayMinSeconds,
                defaultDelayMaxSeconds: detailedSettings.defaultDelayMaxSeconds,
                defaultRepostEveryNth: detailedSettings.defaultRepostEveryNth,
                defaultSkipProbability: detailedSettings.defaultSkipProbability,
                defaultMaxRepostsPerDay: detailedSettings.defaultMaxRepostsPerDay,
                defaultDropAuthor: detailedSettings.defaultDropAuthor,
                defaultDropMediaCaptions: detailedSettings.defaultDropMediaCaptions,
                defaultRemoveSignature: detailedSettings.defaultRemoveSignature,
                defaultRemoveLinks: detailedSettings.defaultRemoveLinks,
                defaultSourceModeOverride: detailedSettings.defaultSourceModeOverride ?? undefined,
            },
        });
    }

    const destinations = detailedSettings?.destinations ?? [];
    const removedDestinations = detailedSettings?.removedDestinations ?? [];

    return (
        <Card className="relative hover:shadow-md transition-shadow">
            <Button
                variant="ghost"
                size="icon"
                className="absolute top-2 right-2 h-7 w-7 text-muted-foreground hover:text-destructive"
                onClick={() => setIsDeleteOpen(true)}
                title="Удалить настройки репоста"
            >
                <X className="h-4 w-4"/>
            </Button>

            <CardHeader>
                <div className="flex items-center justify-between gap-4 pr-8">
                    <div className="flex flex-wrap items-center gap-2 min-w-0">
                        <CardTitle className="text-xl truncate">{settings.name}</CardTitle>
                        <Badge variant="outline" className="text-xs shrink-0">
                            {REPOST_SOURCE_MODE_LABELS[settings.sourceMode]}
                        </Badge>
                    </div>
                    <label className="flex items-center gap-2 text-sm text-muted-foreground shrink-0">
                        {settings.isActive ? "Репост включён" : "Репост выключен"}
                        {isUpdatingSettings ? (
                            <Loader2 className="h-4 w-4 mx-2.5 animate-spin"/>
                        ) : (
                            <Switch
                                checked={settings.isActive}
                                onCheckedChange={handleToggleSettings}
                                disabled={!detailedSettings}
                            />
                        )}
                    </label>
                </div>
                <CardDescription className="flex flex-wrap items-center gap-x-3 gap-y-1">
                    <span>Сессия: {detailedSettings?.telegramSessionName || "Загрузка..."}</span>
                    {settings.scheduleName && settings.scheduleName !== settings.name && (
                        <span>Канал: {settings.scheduleName}</span>
                    )}
                    {detailedSettings && (
                        <span>
                            Отправок сегодня: {detailedSettings.sessionPostsToday}
                            {detailedSettings.maxSessionPostsPerDay != null && `/${detailedSettings.maxSessionPostsPerDay}`}
                        </span>
                    )}
                </CardDescription>
            </CardHeader>

            <CardContent className="space-y-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex flex-wrap items-center gap-2">
                        <h4 className="text-sm font-semibold">Целевые каналы</h4>
                        <span className="text-sm text-muted-foreground">
                            включено{" "}
                            <span className="font-semibold text-foreground">{settings.activeDestinationsCount}</span>
                            {" "}из {settings.destinationsCount}
                        </span>
                        {settings.problemDestinationsCount > 0 && (
                            <Badge
                                variant="destructive"
                                className="text-xs"
                                title="Аккаунт забанен в чате или его там нет — они во вкладке «Баны и удалённые»"
                            >
                                баны и без доступа: {settings.problemDestinationsCount}
                            </Badge>
                        )}
                    </div>
                    <div className="flex flex-wrap items-center gap-2">
                        <Button
                            variant="outline"
                            size="sm"
                            onClick={() => setIsPromoPoolOpen(true)}
                            className="gap-1"
                            disabled={!detailedSettings}
                        >
                            <Images className="h-3 w-3"/>
                            Пул медиа ({settings.activePromoItemsCount ?? 0}/{settings.promoItemsCount ?? 0})
                        </Button>
                        <Link to={`/repost-logs?settingsId=${settings.id}`}>
                            <Button variant="outline" size="sm" className="gap-1">
                                <ScrollText className="h-3 w-3"/>
                                Логи
                            </Button>
                        </Link>
                        <Button
                            variant="outline"
                            size="sm"
                            onClick={() => setIsDefaultsDialogOpen(true)}
                            className="gap-1"
                            disabled={!detailedSettings}
                        >
                            <Settings className="h-3 w-3"/>
                            Общие настройки
                        </Button>
                        <Button
                            variant="outline"
                            size="sm"
                            onClick={() => setIsAddDialogOpen(true)}
                            className="gap-1"
                        >
                            <Plus className="h-3 w-3"/>
                            Добавить канал
                        </Button>
                    </div>
                </div>

                {isLoading ? (
                    <div className="flex items-center justify-center py-4">
                        <Loader2 className="h-6 w-6 animate-spin text-muted-foreground"/>
                        <span className="ml-2 text-sm text-muted-foreground">
                            Загрузка каналов...
                        </span>
                    </div>
                ) : destinations.length === 0 && removedDestinations.length === 0 ? (
                    <p className="text-sm text-muted-foreground p-4 border rounded text-center">
                        Целевые каналы не добавлены.{" "}
                        <Button
                            variant="link"
                            className="p-0 h-auto"
                            onClick={() => setIsAddDialogOpen(true)}
                        >
                            Добавить первый канал
                        </Button>
                    </p>
                ) : (
                    <RepostDestinationsList
                        settingsId={settings.id}
                        destinations={destinations}
                        removedDestinations={removedDestinations}
                        onChanged={handleChanged}
                    />
                )}
            </CardContent>

            <AddDestinationDialog
                settingsId={settings.id}
                open={isAddDialogOpen}
                onOpenChange={setIsAddDialogOpen}
                onSuccess={handleChanged}
            />

            {detailedSettings && (
                <RepostDefaultsDialog
                    settings={detailedSettings}
                    open={isDefaultsDialogOpen}
                    onOpenChange={setIsDefaultsDialogOpen}
                    onSuccess={handleChanged}
                />
            )}

            {detailedSettings && (
                <RepostPromoPoolDialog
                    settingsId={settings.id}
                    campaignName={settings.name}
                    poolRepeatMode={detailedSettings.poolRepeatMode}
                    poolRepeatCooldownDays={detailedSettings.poolRepeatCooldownDays}
                    items={detailedSettings.promoItems ?? []}
                    open={isPromoPoolOpen}
                    onOpenChange={setIsPromoPoolOpen}
                    onChanged={handleChanged}
                />
            )}

            <ConfirmActionDialog
                open={isDeleteOpen}
                onOpenChange={setIsDeleteOpen}
                title="Удалить настройки репоста?"
                description={
                    <>
                        Кампания <strong>{settings.name}</strong> удалится вместе со всеми
                        целевыми каналами ({settings.destinationsCount}). Это действие нельзя отменить.
                    </>
                }
                confirmLabel="Удалить"
                isPending={isDeletingSettings}
                onConfirm={() => deleteSettings({id: settings.id})}
            />
        </Card>
    );
}
